using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Adapters.Sql.Tables;
using OrderPlane.Functions.Core.Admin;
using OrderPlane.Functions.Core.Ingest;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// The re-run's guarded update: only FAILED and REJECTED orders move, and the outbox row commits with them (ADR-0003 §9).
/// </summary>
[Collection(ParkedOrders.Name)]
public sealed class RerunRepositoryTests(RelayDatabase database)
{
    private const string Grab = "grab";
    private const string Payload = """{"orderID":"rerun"}""";

    private static readonly DateTimeOffset _now = new(2026, 12, 17, 4, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("FAILED", "TIMEOUT")]
    [InlineData("REJECTED", "MAPPING_FAILED")]
    public async Task A_failed_or_rejected_order_is_queued_with_one_more_rerun_and_its_message(string status, string reasonCode)
    {
        (long orderId, RerunTarget target) = await AddOrderAsync();
        await SetStateAsync(orderId, status, reasonCode);

        RerunOrder? queued = await QueueAsync(target);

        Assert.NotNull(queued);
        Assert.Equal(orderId, queued.OrderId);
        Assert.Equal((short)1, queued.RerunCount);
        Order order = await OrderAsync(orderId);
        Assert.Equal(OrderStatus.Queued, order.Status);
        Assert.Null(order.ReasonCode);
        Assert.Equal((short)0, order.AttemptCount);
        Assert.Equal(_now, order.StatusChangedAt);
        OutboxMessage message = await OutboxRowAsync(orderId);
        Assert.Equal(ProcessingType.Rerun, message.ProcessingType);
    }

    [Theory]
    [InlineData("COMPLETED")]
    [InlineData("REQUIRE_SETUP")]
    [InlineData("QUEUED")]
    public async Task Any_other_status_is_left_alone_and_named(string status)
    {
        (long orderId, RerunTarget target) = await AddOrderAsync();
        await SetOtherStateAsync(orderId, status);

        RerunOrder? queued = await QueueAsync(target);
        string? found = await StatusAsync(target);

        Assert.Null(queued);
        Assert.Equal(status, found);
        Order order = await OrderAsync(orderId);
        Assert.Equal((short)0, order.RerunCount);
    }

    [Fact]
    public async Task A_second_rerun_counts_on()
    {
        (long orderId, RerunTarget target) = await AddOrderAsync();
        await SetStateAsync(orderId, "FAILED", "TIMEOUT");
        await QueueAsync(target);
        await SetStateAsync(orderId, "FAILED", "TIMEOUT");

        RerunOrder? second = await QueueAsync(target);

        Assert.Equal((short)2, second?.RerunCount);
    }

    [Fact]
    public async Task An_unknown_order_has_no_status()
    {
        string? status = await StatusAsync(new RerunTarget(Grab, Guid.NewGuid().ToString("N")));

        Assert.Null(status);
    }

    private async Task<RerunOrder?> QueueAsync(RerunTarget target)
    {
        await using RelayDbContext context = database.CreateContext();
        RerunOrder? queued = null;

        async Task Queue(CancellationToken cancellationToken)
        {
            queued = await new RerunRepository(context).QueueForRerunAsync(target, _now, cancellationToken);
            if (queued is not null)
            {
                OrderMessage message = new(target.Platform, target.PlatformOrderId, null, ProcessingType.Rerun);
                await new OutboxRepository(context).AddAsync(queued.OrderId, message, null, cancellationToken);
            }
        }

        await new RelayUnitOfWork(context).RunInTransactionAsync(Queue, Ct);
        return queued;
    }

    private async Task<string?> StatusAsync(RerunTarget target)
    {
        await using RelayDbContext context = database.CreateContext();
        return await new RerunRepository(context).FindStatusAsync(target, Ct);
    }

    private async Task<(long OrderId, RerunTarget Target)> AddOrderAsync()
    {
        string platformOrderId = Guid.NewGuid().ToString("N");
        InboundEnvelope envelope = new(platformOrderId, Guid.NewGuid().ToString("N"), null, false);

        await using RelayDbContext context = database.CreateContext();
        long orderId = await new OrderRepository(context).AddOrderAsync(Grab, envelope, Payload, Ct);
        return (orderId, new RerunTarget(Grab, platformOrderId));
    }

    private async Task SetStateAsync(long orderId, string status, string reasonCode)
    {
        await using RelayDbContext context = database.CreateContext();
        await context.Database.ExecuteSqlAsync($"""
            UPDATE dbo.Orders
            SET Status = {status}, ReasonCode = {reasonCode}, AttemptCount = 5
            WHERE Id = {orderId}
            """, Ct);
    }

    /// <summary>
    /// A completed order needs its POS fields, and a parked one its reason, or SQL's checks refuse the state.
    /// </summary>
    private async Task SetOtherStateAsync(long orderId, string status)
    {
        await using RelayDbContext context = database.CreateContext();
        if (status == "COMPLETED")
        {
            int posOrderId = Random.Shared.Next(1, int.MaxValue);
            await context.Database.ExecuteSqlAsync($"""
                UPDATE dbo.Orders SET Status = 'COMPLETED', SyncedVersion = 1, PosOrderId = {posOrderId} WHERE Id = {orderId}
                """, Ct);
            return;
        }

        if (status == "REQUIRE_SETUP")
        {
            await SetStateAsync(orderId, status, "STORE_NOT_SET_UP");
            return;
        }

        await context.Database.ExecuteSqlAsync($"UPDATE dbo.Orders SET Status = {status} WHERE Id = {orderId}", Ct);
    }

    private async Task<Order> OrderAsync(long orderId)
    {
        await using RelayDbContext context = database.CreateContext();
        return await context.Orders
            .AsNoTracking()
            .SingleAsync(row => row.Id == orderId, Ct);
    }

    private async Task<OutboxMessage> OutboxRowAsync(long orderId)
    {
        await using RelayDbContext context = database.CreateContext();
        return await context.OutboxMessages
            .AsNoTracking()
            .Where(row => row.OrderId == orderId)
            .OrderByDescending(row => row.Id)
            .FirstAsync(Ct);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
