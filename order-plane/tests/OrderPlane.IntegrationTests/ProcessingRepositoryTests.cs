using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Adapters.Sql.Tables;
using OrderPlane.Functions.Core.Ingest;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Core.Recovery;
using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// The processor's SQL: the claim takes a due order once, and the result write only lands with our lease (ADR-0003 §6).
/// </summary>
public sealed class ProcessingRepositoryTests(RelayDatabase database)
{
    private const string Grab = "grab";
    private const string Payload = """{"orderID":"first"}""";

    private static readonly TimeSpan _lease = TimeSpan.FromSeconds(45);

    [Fact]
    public async Task A_due_order_is_claimed_once()
    {
        (_, ProcessingRequest request) = await AddOrderAsync("1-STORE");
        DateTimeOffset now = DateTimeOffset.UtcNow;

        Task<Claim> first = ClaimAsync(request, now);
        Task<Claim> second = ClaimAsync(request, now);
        Claim[] claims = await Task.WhenAll(first, second);

        Claim claimed = Assert.Single(claims, claim => claim.State == ClaimState.Claimed);
        Assert.Single(claims, claim => claim.State == ClaimState.LeaseHeld);
        Assert.Equal(1, claimed.Order!.Version);
        Assert.Equal(Payload, claimed.Order.RawPayload);
        Assert.Equal("1-STORE", claimed.Order.PlatformStoreId);
    }

    [Fact]
    public async Task A_leased_order_names_its_lease()
    {
        (long orderId, ProcessingRequest request) = await AddOrderAsync("1-STORE");
        DateTimeOffset now = DateTimeOffset.UtcNow;
        Claim first = await ClaimAsync(request, now);

        Claim second = await ClaimAsync(request, now + TimeSpan.FromSeconds(1));

        Assert.Equal(ClaimState.LeaseHeld, second.State);
        Assert.Equal(new HeldLease(orderId, first.Order!.LeaseExpiresAt), second.Held);
    }

    [Fact]
    public async Task An_expired_lease_can_be_claimed_again()
    {
        (_, ProcessingRequest request) = await AddOrderAsync("1-STORE");
        DateTimeOffset now = DateTimeOffset.UtcNow;
        await ClaimAsync(request, now);

        Claim again = await ClaimAsync(request, now + TimeSpan.FromMinutes(1));

        Assert.Equal(ClaimState.Claimed, again.State);
    }

    [Fact]
    public async Task A_completed_order_is_not_due()
    {
        (long orderId, ProcessingRequest request) = await AddOrderAsync("1-STORE");
        await SetStatusAsync(orderId, "COMPLETED");

        Claim claim = await ClaimAsync(request, DateTimeOffset.UtcNow);

        Assert.Equal(ClaimState.NotDue, claim.State);
    }

    [Fact]
    public async Task A_retry_not_yet_due_is_not_due()
    {
        (long orderId, ProcessingRequest request) = await AddOrderAsync("1-STORE");
        await SetStatusAsync(orderId, "RETRY_SCHEDULED");

        Claim claim = await ClaimAsync(request, DateTimeOffset.UtcNow);

        Assert.Equal(ClaimState.NotDue, claim.State);
    }

    [Fact]
    public async Task An_unknown_order_is_not_found()
    {
        ProcessingRequest request = new(Grab, Guid.NewGuid().ToString("N"), null, ProcessingType.NewOrder);

        Claim claim = await ClaimAsync(request, DateTimeOffset.UtcNow);

        Assert.Equal(ClaimState.NotFound, claim.State);
        Assert.Null(claim.Order);
    }

    [Fact]
    public async Task The_store_is_found_with_its_customer()
    {
        (string platformStoreId, PosStoreRef expected) = await AddStoreAsync();

        PosStoreRef? store = await FindStoreAsync(platformStoreId);

        Assert.Equal(expected, store);
    }

    [Fact]
    public async Task An_unknown_store_is_null()
    {
        PosStoreRef? store = await FindStoreAsync(Guid.NewGuid().ToString("N"));

        Assert.Null(store);
    }

    [Fact]
    public async Task A_completed_write_saves_everything_and_clears_the_lease()
    {
        (string platformStoreId, PosStoreRef store) = await AddStoreAsync();
        (long orderId, ProcessingRequest request) = await AddOrderAsync(platformStoreId);
        Claim claim = await ClaimAsync(request, DateTimeOffset.UtcNow);
        ResultWrite write = Completed(claim.Order!, store);

        bool written = await WriteAsync(write);

        Assert.True(written);
        Order order = await OrderAsync(orderId);
        Assert.Equal(OrderStatus.Completed, order.Status);
        Assert.Null(order.ReasonCode);
        Assert.Equal(123456, order.PosOrderId);
        Assert.Equal((short)1, order.SyncedVersion);
        Assert.Equal(store.PosStoreId, order.PosStoreId);
        Assert.Equal(store.PosCustomerId, order.PosCustomerId);
        Assert.Equal(1, order.AttemptCount);
        Assert.Null(order.LeaseExpiresAt);
        Assert.Null(order.NextTryAt);

        ProcessingResult row = Assert.Single(await ResultsAsync(orderId));
        Assert.Equal(PosCall.Answered, row.PosCall);
        Assert.Equal((short)201, row.PosHttpResponseStatusCode);
        Assert.Equal(write.IdempotencyKey, row.IdempotencyKey);
        Assert.Equal(40, row.PosCallDurationMs);
        Assert.Equal(OrderStatus.Completed, row.ResultStatus);
        Assert.Equal((short)1, row.AttemptNumber);
        Assert.Equal((short)1, row.Version);
        Assert.Equal(write.TraceId, row.TraceId);
    }

    [Fact]
    public async Task A_parked_write_sets_the_reason_and_next_try()
    {
        (string platformStoreId, PosStoreRef store) = await AddStoreAsync();
        (long orderId, ProcessingRequest request) = await AddOrderAsync(platformStoreId);
        Claim claim = await ClaimAsync(request, DateTimeOffset.UtcNow);
        DateTimeOffset nextTry = DateTimeOffset.UtcNow.AddMinutes(1);
        ResultWrite write = Completed(claim.Order!, store) with
        {
            Status = OrderStatus.RetryScheduled,
            ReasonCode = ReasonCodes.PosError,
            StatusCode = 500,
            PosOrderId = null,
            ErrorDetail = "POS is down",
            NextTryAt = nextTry,
        };

        await WriteAsync(write);

        Order order = await OrderAsync(orderId);
        Assert.Equal(OrderStatus.RetryScheduled, order.Status);
        Assert.Equal(ReasonCodes.PosError, order.ReasonCode);
        Assert.NotNull(order.NextTryAt);
        Assert.Null(order.PosOrderId);
        Assert.Equal(store.PosStoreId, order.PosStoreId);
        ProcessingResult row = Assert.Single(await ResultsAsync(orderId));
        Assert.Equal("POS is down", row.ErrorDetail);
    }

    [Fact]
    public async Task A_write_with_someone_elses_lease_writes_nothing()
    {
        (string platformStoreId, PosStoreRef store) = await AddStoreAsync();
        (long orderId, ProcessingRequest request) = await AddOrderAsync(platformStoreId);
        Claim claim = await ClaimAsync(request, DateTimeOffset.UtcNow);
        ResultWrite write = Completed(claim.Order!, store) with { Lease = claim.Order!.LeaseExpiresAt.AddSeconds(1) };

        bool written = await WriteAsync(write);

        Assert.False(written);
        Assert.Empty(await ResultsAsync(orderId));
        Assert.Equal(OrderStatus.Received, (await OrderAsync(orderId)).Status);
    }

    /// <summary>
    /// A commit whose acknowledgement was lost is replayed by the retrying strategy (ADR-0026 §2).
    /// </summary>
    [Fact]
    public async Task A_replayed_write_adds_no_second_row()
    {
        (string platformStoreId, PosStoreRef store) = await AddStoreAsync();
        (long orderId, ProcessingRequest request) = await AddOrderAsync(platformStoreId);
        Claim claim = await ClaimAsync(request, DateTimeOffset.UtcNow);
        ResultWrite write = Completed(claim.Order!, store);

        bool first = await WriteAsync(write);
        bool second = await WriteAsync(write);

        Assert.True(first);
        Assert.False(second);
        Assert.Single(await ResultsAsync(orderId));
    }

    [Fact]
    public async Task A_newer_version_keeps_the_status()
    {
        (string platformStoreId, PosStoreRef store) = await AddStoreAsync();
        (long orderId, ProcessingRequest request) = await AddOrderAsync(platformStoreId);
        Claim claim = await ClaimAsync(request, DateTimeOffset.UtcNow);
        await AddEditAsync(orderId);

        bool written = await WriteAsync(Completed(claim.Order!, store));

        Assert.True(written);
        Order order = await OrderAsync(orderId);
        Assert.Equal(OrderStatus.Received, order.Status);
        Assert.Equal(123456, order.PosOrderId);
        Assert.Equal(store.PosStoreId, order.PosStoreId);
        Assert.Null(order.LeaseExpiresAt);
        Assert.Single(await ResultsAsync(orderId));
    }

    [Fact]
    public async Task A_claim_carries_the_pos_number_of_a_synced_order()
    {
        (string platformStoreId, PosStoreRef store) = await AddStoreAsync();
        (_, ProcessingRequest request) = await AddOrderAsync(platformStoreId);
        Claim first = await ClaimAsync(request, DateTimeOffset.UtcNow);
        Assert.Null(first.Order!.PosOrderId);
        await WriteAsync(Completed(first.Order!, store));
        await RestartWithEditAsync(request.PlatformOrderId);

        Claim second = await ClaimAsync(request, DateTimeOffset.UtcNow);

        Assert.Equal(ClaimState.Claimed, second.State);
        Assert.Equal(123456, second.Order!.PosOrderId);
        Assert.Equal((short)2, second.Order.Version);
    }

    /// <summary>
    /// A completed order has no reason (CK_Orders_ReasonCode); the run's reason stays on its result row.
    /// </summary>
    [Fact]
    public async Task A_completed_result_with_a_reason_leaves_the_order_without_one()
    {
        (string platformStoreId, PosStoreRef store) = await AddStoreAsync();
        (long orderId, ProcessingRequest request) = await AddOrderAsync(platformStoreId);
        Claim claim = await ClaimAsync(request, DateTimeOffset.UtcNow);
        ResultWrite write = Completed(claim.Order!, store) with { ReasonCode = ReasonCodes.AlreadyInPos };

        bool written = await WriteAsync(write);

        Assert.True(written);
        Order order = await OrderAsync(orderId);
        Assert.Equal(OrderStatus.Completed, order.Status);
        Assert.Null(order.ReasonCode);
        ProcessingResult row = Assert.Single(await ResultsAsync(orderId));
        Assert.Equal(ReasonCodes.AlreadyInPos, row.ReasonCode);
    }

    /// <summary>
    /// The health check reads the store the last run saved, and the latest version to look up (M2 design).
    /// </summary>
    [Fact]
    public async Task A_health_check_target_carries_the_saved_store_and_latest_version()
    {
        (string platformStoreId, PosStoreRef store) = await AddStoreAsync();
        (long orderId, ProcessingRequest request) = await AddOrderAsync(platformStoreId);
        Claim claim = await ClaimAsync(request, DateTimeOffset.UtcNow);
        await WriteAsync(Completed(claim.Order!, store));
        await AddEditAsync(orderId);

        HealthCheckTarget? target = await FindHealthCheckTargetAsync(request);

        Assert.Equal(new HealthCheckTarget(orderId, """{"orderID":"edited"}""", store.PosStoreId, store.PosCustomerId), target);
    }

    [Fact]
    public async Task An_order_never_run_against_a_store_has_no_health_check_target()
    {
        (string platformStoreId, _) = await AddStoreAsync();
        (_, ProcessingRequest request) = await AddOrderAsync(platformStoreId);

        HealthCheckTarget? target = await FindHealthCheckTargetAsync(request);

        Assert.Null(target);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task RestartWithEditAsync(string platformOrderId)
    {
        await using RelayDbContext context = database.CreateContext();
        OrderRepository orders = new(context);
        long? orderId = await orders.RestartForEditAsync(Grab, platformOrderId, Ct);
        await orders.AddEditVersionAsync(orderId!.Value, """{"orderID":"edited"}""", Ct);
    }

    private static ResultWrite Completed(ClaimedOrder order, PosStoreRef store)
    {
        return new ResultWrite(
            order.OrderId,
            order.Version,
            order.LeaseExpiresAt,
            OrderStatus.Completed,
            null,
            PosCall.Answered,
            201,
            $"grab:{order.OrderId}:v1:r0",
            40,
            1,
            null,
            "0af7651916cd43dd8448eb211c80319c",
            store,
            123456,
            null);
    }

    private async Task<(long OrderId, ProcessingRequest Request)> AddOrderAsync(string platformStoreId)
    {
        string platformOrderId = Guid.NewGuid().ToString("N");
        InboundEnvelope envelope = new(platformOrderId, platformStoreId, null, false);

        await using RelayDbContext context = database.CreateContext();
        long orderId = await new OrderRepository(context).AddOrderAsync(Grab, envelope, Payload, Ct);
        return (orderId, new ProcessingRequest(Grab, platformOrderId, null, ProcessingType.NewOrder));
    }

    private async Task AddEditAsync(long orderId)
    {
        await using RelayDbContext context = database.CreateContext();
        await new OrderRepository(context).AddEditVersionAsync(orderId, """{"orderID":"edited"}""", Ct);
    }

    /// <summary>
    /// A customer, its POS store and a Grab store mapped to it, with numbers no other test uses.
    /// </summary>
    private async Task<(string PlatformStoreId, PosStoreRef Store)> AddStoreAsync()
    {
        int posCustomerId = Random.Shared.Next(100_000, int.MaxValue);
        var posStoreId = Guid.NewGuid();
        string platformStoreId = Guid.NewGuid().ToString("N");

        await using RelayDbContext context = database.CreateContext();
        context.PosCustomers.Add(new PosCustomer { PosCustomerId = posCustomerId, Name = "Test customer" });
        context.PosStores.Add(new PosStore { PosStoreId = posStoreId, PosCustomerId = posCustomerId, Name = "Test store" });
        context.PlatformStores.Add(new PlatformStore { Platform = Grab, PlatformStoreId = platformStoreId, PosStoreId = posStoreId });
        await context.SaveChangesAsync(Ct);

        return (platformStoreId, new PosStoreRef(posStoreId, posCustomerId));
    }

    private async Task<Claim> ClaimAsync(ProcessingRequest request, DateTimeOffset now)
    {
        await using RelayDbContext context = database.CreateContext();
        return await new ProcessingRepository(context).ClaimAsync(request, now, now + _lease, Ct);
    }

    private async Task<HealthCheckTarget?> FindHealthCheckTargetAsync(ProcessingRequest request)
    {
        await using RelayDbContext context = database.CreateContext();
        return await new ProcessingRepository(context).FindHealthCheckTargetAsync(request.Platform, request.PlatformOrderId, Ct);
    }

    private async Task<PosStoreRef?> FindStoreAsync(string platformStoreId)
    {
        await using RelayDbContext context = database.CreateContext();
        return await new ProcessingRepository(context).FindStoreAsync(Grab, platformStoreId, Ct);
    }

    /// <summary>
    /// Runs the write as the service does: inside the unit of work's transaction.
    /// </summary>
    private async Task<bool> WriteAsync(ResultWrite write)
    {
        await using RelayDbContext context = database.CreateContext();
        ProcessingRepository repository = new(context);
        bool written = false;

        async Task Write(CancellationToken cancellationToken)
        {
            written = await repository.WriteResultAsync(write, DateTimeOffset.UtcNow, cancellationToken);
        }

        await new RelayUnitOfWork(context).RunInTransactionAsync(Write, Ct);
        return written;
    }

    private async Task<Order> OrderAsync(long orderId)
    {
        await using RelayDbContext context = database.CreateContext();
        return await context.Orders
            .AsNoTracking()
            .SingleAsync(row => row.Id == orderId, Ct);
    }

    private async Task<List<ProcessingResult>> ResultsAsync(long orderId)
    {
        await using RelayDbContext context = database.CreateContext();
        return await context.ProcessingResults
            .AsNoTracking()
            .Where(row => row.OrderId == orderId)
            .ToListAsync(Ct);
    }

    /// <summary>
    /// <c>COMPLETED</c> needs its POS number; <c>RETRY_SCHEDULED</c> waits five minutes (data model: Orders).
    /// </summary>
    private async Task SetStatusAsync(long orderId, string status)
    {
        await using RelayDbContext context = database.CreateContext();
        if (status == "COMPLETED")
        {
            await context.Database.ExecuteSqlAsync($"""
                UPDATE dbo.Orders
                SET Status = 'COMPLETED', PosOrderId = 1, SyncedVersion = 1
                WHERE Id = {orderId}
                """, Ct);
            return;
        }

        await context.Database.ExecuteSqlAsync($"""
            UPDATE dbo.Orders
            SET Status = 'RETRY_SCHEDULED', ReasonCode = 'TIMEOUT', AttemptCount = 1,
                NextTryAt = DATEADD(MINUTE, 5, TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00'))
            WHERE Id = {orderId}
            """, Ct);
    }
}
