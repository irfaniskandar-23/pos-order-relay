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
public sealed class RecoveryRepositoryTests(RelayDatabase database)
{
    private const string Grab = "grab";
    private const string Payload = """{"orderID":"first"}""";

    private static readonly DateTimeOffset _now = new(2026, 12, 10, 4, 0, 0, TimeSpan.Zero);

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
