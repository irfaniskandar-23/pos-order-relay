using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Adapters.Sql.Tables;
using OrderPlane.Functions.Core.Ingest;
using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Core.Recovery;
using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// A completion releases the store's parked orders, found by saved store or by linked platform store (ADR-0003 §9).
/// </summary>
[Collection(ParkedOrders.Name)]
public sealed class RecoveryRepositoryTests(RelayDatabase database)
{
    private const string Grab = "grab";
    private const string Payload = """{"orderID":"first"}""";

    private static readonly DateTimeOffset _now = new(2026, 12, 10, 4, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Every other test's orders are newer, so only orders these tests backdate can be late against it.
    /// </summary>
    private static readonly DateTimeOffset _checkTime = new(2000, 1, 1, 3, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Earlier than any other test's orders, so the database-wide Stuck count sees only this test's.
    /// </summary>
    private static readonly DateTimeOffset _stuckCheckTime = new(1990, 1, 1, 3, 0, 0, TimeSpan.Zero);

    private static readonly TimeSpan _margin = TimeSpan.FromMinutes(10);

    [Fact]
    public async Task Parked_orders_of_the_store_are_queued_again()
    {
        (string platformStoreId, Guid posStoreId, int posCustomerId) = await AddStoreAsync();
        long keyRefused = await AddOrderAsync(platformStoreId);
        await ParkAsync(keyRefused, "POS_KEY_REFUSED", posStoreId, posCustomerId);
        long notSetUp = await AddOrderAsync(platformStoreId);
        await ParkAsync(notSetUp, "STORE_NOT_SET_UP", null, null);

        IReadOnlyList<ReleasedOrder> released = await ReleaseAsync(posStoreId);

        var releasedIds = released
            .Select(order => order.OrderId)
            .Order()
            .ToList();
        Assert.Equal([keyRefused, notSetUp], releasedIds);
        foreach (long orderId in new[] { keyRefused, notSetUp })
        {
            Order order = await OrderAsync(orderId);
            Assert.Equal(OrderStatus.Queued, order.Status);
            Assert.Null(order.ReasonCode);
            Assert.Equal((short)0, order.AttemptCount);
            Assert.Equal(_now, order.StatusChangedAt);
        }
    }

    [Fact]
    public async Task A_released_order_carries_its_message_fields()
    {
        (string platformStoreId, Guid posStoreId, int posCustomerId) = await AddStoreAsync();
        long orderId = await AddOrderAsync(platformStoreId);
        await ParkAsync(orderId, "POS_KEY_MISSING", posStoreId, posCustomerId);
        Order parked = await OrderAsync(orderId);

        ReleasedOrder released = Assert.Single(await ReleaseAsync(posStoreId));

        Assert.Equal(new ReleasedOrder(orderId, Grab, parked.PlatformOrderId, null), released);
    }

    [Fact]
    public async Task Other_stores_and_other_statuses_are_untouched()
    {
        (string platformStoreId, Guid posStoreId, int posCustomerId) = await AddStoreAsync();
        (string otherPlatformStoreId, Guid otherPosStoreId, int otherCustomerId) = await AddStoreAsync();
        long otherStores = await AddOrderAsync(otherPlatformStoreId);
        await ParkAsync(otherStores, "POS_KEY_REFUSED", otherPosStoreId, otherCustomerId);
        long failed = await AddOrderAsync(platformStoreId);
        await FailAsync(failed, posStoreId, posCustomerId);

        IReadOnlyList<ReleasedOrder> released = await ReleaseAsync(posStoreId);

        Order stillParked = await OrderAsync(otherStores);
        Order stillFailed = await OrderAsync(failed);
        Assert.Empty(released);
        Assert.Equal(OrderStatus.RequireSetup, stillParked.Status);
        Assert.Equal(OrderStatus.Failed, stillFailed.Status);
    }

    [Fact]
    public async Task Stuck_counts_orders_whose_next_step_is_late()
    {
        (string platformStoreId, _, _) = await AddStoreAsync();
        long late = await AddOrderAsync(platformStoreId);
        await SetStateAsync(late, "QUEUED", null, _stuckCheckTime.AddMinutes(-11), null);
        long running = await AddOrderAsync(platformStoreId);
        await SetStateAsync(running, "QUEUED", null, _stuckCheckTime.AddMinutes(-5), null);
        long lateRetry = await AddOrderAsync(platformStoreId);
        await SetStateAsync(lateRetry, "RETRY_SCHEDULED", "POS_ERROR", _stuckCheckTime.AddHours(-1), _stuckCheckTime.AddMinutes(-11));
        long dueRetry = await AddOrderAsync(platformStoreId);
        await SetStateAsync(dueRetry, "RETRY_SCHEDULED", "POS_ERROR", _stuckCheckTime.AddHours(-1), _stuckCheckTime.AddMinutes(-5));

        int stuck = await CountStuckAsync();

        Assert.Equal(2, stuck);
    }

    [Fact]
    public async Task Failure_rates_group_by_platform_store_over_the_day()
    {
        (string platformStoreId, Guid posStoreId, int posCustomerId) = await AddStoreAsync();
        DateTimeOffset from = new(1999, 12, 30, 0, 0, 0, TimeSpan.FromHours(8));
        DateTimeOffset inside = from.AddHours(12);
        await AddDayOrderAsync(platformStoreId, inside, "COMPLETED", null, null);
        await AddDayOrderAsync(platformStoreId, inside, "FAILED", "TIMEOUT", null);
        await AddDayOrderAsync(platformStoreId, inside, "REJECTED", "MAPPING_FAILED", null);
        long parked = await AddDayOrderAsync(platformStoreId, inside, "REQUIRE_SETUP", "POS_KEY_REFUSED", null);
        await SetStoreAsync(parked, posStoreId, posCustomerId);
        await AddDayOrderAsync(platformStoreId, inside, "QUEUED", null, null);
        await AddDayOrderAsync(platformStoreId, from.AddDays(1), "FAILED", "TIMEOUT", null);
        await AddDayOrderAsync(platformStoreId, from.AddMinutes(-1), "FAILED", "TIMEOUT", null);

        IReadOnlyList<StoreFailureRate> rates = await FailureRatesAsync(from, from.AddDays(1));

        StoreFailureRate rate = Assert.Single(rates, store => store.PlatformStoreId == platformStoreId);
        Assert.Equal(new StoreFailureRate(Grab, platformStoreId, 5, 4), rate);
    }

    [Fact]
    public async Task The_daily_release_frees_the_oldest_parked_order_of_each_store()
    {
        (string platformStoreId, _, _) = await AddStoreAsync();
        long older = await AddOrderAsync(platformStoreId);
        await ParkAsync(older, "STORE_NOT_SET_UP", null, null);
        long newer = await AddOrderAsync(platformStoreId);
        await ParkAsync(newer, "STORE_NOT_SET_UP", null, null);
        string unlinkedStoreId = Guid.NewGuid().ToString("N");
        long unlinked = await AddOrderAsync(unlinkedStoreId);
        await ParkAsync(unlinked, "STORE_NOT_SET_UP", null, null);

        IReadOnlyList<ReleasedOrder> released = await ReleaseOnePerStoreAsync();

        var releasedIds = released
            .Select(order => order.OrderId)
            .ToList();
        Order stillParked = await OrderAsync(newer);
        Assert.Contains(older, releasedIds);
        Assert.Contains(unlinked, releasedIds);
        Assert.DoesNotContain(newer, releasedIds);
        Assert.Equal(OrderStatus.RequireSetup, stillParked.Status);
    }

    private async Task<int> CountStuckAsync()
    {
        await using RelayDbContext context = database.CreateContext();
        return await new RecoveryRepository(context).CountStuckAsync(_stuckCheckTime, _margin, _margin, Ct);
    }

    private async Task<IReadOnlyList<StoreFailureRate>> FailureRatesAsync(DateTimeOffset from, DateTimeOffset to)
    {
        await using RelayDbContext context = database.CreateContext();
        return await new RecoveryRepository(context).FailureRatesAsync(from, to, _checkTime, _margin, _margin, Ct);
    }

    private async Task<IReadOnlyList<ReleasedOrder>> ReleaseOnePerStoreAsync()
    {
        await using RelayDbContext context = database.CreateContext();
        IReadOnlyList<ReleasedOrder> released = [];

        async Task Release(CancellationToken cancellationToken)
        {
            released = await new RecoveryRepository(context).ReleaseOnePerStoreAsync(_now, cancellationToken);
        }

        await new RelayUnitOfWork(context).RunInTransactionAsync(Release, Ct);
        return released;
    }

    /// <summary>
    /// An order received at the given time, already in the given status, as the day's count sees it.
    /// </summary>
    private async Task<long> AddDayOrderAsync(string platformStoreId, DateTimeOffset createdAt, string status, string? reasonCode, DateTimeOffset? nextTryAt)
    {
        long orderId = await AddOrderAsync(platformStoreId);
        await using RelayDbContext context = database.CreateContext();
        DateTimeOffset createdAtUtc = createdAt.ToUniversalTime();
        await context.Database.ExecuteSqlAsync($"""
            UPDATE dbo.Orders
            SET CreatedAt = {createdAtUtc}, StatusChangedAt = {createdAtUtc}
            WHERE Id = {orderId}
            """, Ct);
        await SetStateAsync(orderId, status, reasonCode, createdAtUtc, nextTryAt);
        return orderId;
    }

    private async Task SetStateAsync(long orderId, string status, string? reasonCode, DateTimeOffset statusChangedAt, DateTimeOffset? nextTryAt)
    {
        await using RelayDbContext context = database.CreateContext();
        if (status == "COMPLETED")
        {
            int posOrderId = Random.Shared.Next(100_000, int.MaxValue);
            await context.Database.ExecuteSqlAsync($"""
                UPDATE dbo.Orders
                SET Status = 'COMPLETED', PosOrderId = {posOrderId}, SyncedVersion = 1, StatusChangedAt = {statusChangedAt}
                WHERE Id = {orderId}
                """, Ct);
            return;
        }

        await context.Database.ExecuteSqlAsync($"""
            UPDATE dbo.Orders
            SET Status = {status}, ReasonCode = {reasonCode}, StatusChangedAt = {statusChangedAt}, NextTryAt = {nextTryAt}
            WHERE Id = {orderId}
            """, Ct);
    }

    private async Task SetStoreAsync(long orderId, Guid posStoreId, int posCustomerId)
    {
        await using RelayDbContext context = database.CreateContext();
        await context.Database.ExecuteSqlAsync($"""
            UPDATE dbo.Orders
            SET PosStoreId = {posStoreId}, PosCustomerId = {posCustomerId}
            WHERE Id = {orderId}
            """, Ct);
    }

    private async Task<IReadOnlyList<ReleasedOrder>> ReleaseAsync(Guid posStoreId)
    {
        await using RelayDbContext context = database.CreateContext();
        IReadOnlyList<ReleasedOrder> released = [];

        async Task Release(CancellationToken cancellationToken)
        {
            released = await new RecoveryRepository(context).ReleaseParkedAsync(posStoreId, _now, cancellationToken);
        }

        await new RelayUnitOfWork(context).RunInTransactionAsync(Release, Ct);
        return released;
    }

    private async Task<long> AddOrderAsync(string platformStoreId)
    {
        string platformOrderId = Guid.NewGuid().ToString("N");
        InboundEnvelope envelope = new(platformOrderId, platformStoreId, null, false);

        await using RelayDbContext context = database.CreateContext();
        return await new OrderRepository(context).AddOrderAsync(Grab, envelope, Payload, Ct);
    }

    private async Task ParkAsync(long orderId, string reasonCode, Guid? posStoreId, int? posCustomerId)
    {
        await using RelayDbContext context = database.CreateContext();
        await context.Database.ExecuteSqlAsync($"""
            UPDATE dbo.Orders
            SET Status = 'REQUIRE_SETUP', ReasonCode = {reasonCode}, AttemptCount = 2,
                PosStoreId = {posStoreId}, PosCustomerId = {posCustomerId}
            WHERE Id = {orderId}
            """, Ct);
    }

    private async Task FailAsync(long orderId, Guid posStoreId, int posCustomerId)
    {
        await using RelayDbContext context = database.CreateContext();
        await context.Database.ExecuteSqlAsync($"""
            UPDATE dbo.Orders
            SET Status = 'FAILED', ReasonCode = 'TIMEOUT', AttemptCount = 5,
                PosStoreId = {posStoreId}, PosCustomerId = {posCustomerId}
            WHERE Id = {orderId}
            """, Ct);
    }

    /// <summary>
    /// A customer, its POS store and a Grab store linked to it, with numbers no other test uses.
    /// </summary>
    private async Task<(string PlatformStoreId, Guid PosStoreId, int PosCustomerId)> AddStoreAsync()
    {
        int posCustomerId = Random.Shared.Next(100_000, int.MaxValue);
        var posStoreId = Guid.NewGuid();
        string platformStoreId = Guid.NewGuid().ToString("N");

        await using RelayDbContext context = database.CreateContext();
        context.PosCustomers.Add(new PosCustomer { PosCustomerId = posCustomerId, Name = "Test customer" });
        context.PosStores.Add(new PosStore { PosStoreId = posStoreId, PosCustomerId = posCustomerId, Name = "Test store" });
        context.PlatformStores.Add(new PlatformStore { Platform = Grab, PlatformStoreId = platformStoreId, PosStoreId = posStoreId });
        await context.SaveChangesAsync(Ct);

        return (platformStoreId, posStoreId, posCustomerId);
    }

    private async Task<Order> OrderAsync(long orderId)
    {
        await using RelayDbContext context = database.CreateContext();
        return await context.Orders
            .AsNoTracking()
            .SingleAsync(row => row.Id == orderId, Ct);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
