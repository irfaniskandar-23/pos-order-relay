using Microsoft.EntityFrameworkCore;

namespace OpsPortal.Api.Repositories;

public sealed class RelayRepository(RelayDbContext context) : IRelayRepository
{
    public async Task<SystemStatus> GetSystemStatusAsync(CancellationToken cancellationToken)
    {
        SystemStatus status = await context.SystemStatus.SingleAsync(cancellationToken);
        return status;
    }

    public async Task<IReadOnlyList<MerchantStore>> GetStoresAsync(CancellationToken cancellationToken)
    {
        List<MerchantStore> stores = await context.Stores.ToListAsync(cancellationToken);
        return stores;
    }

    public async Task<OrderListPage> GetOrderListAsync(OrderListFilter filter, CancellationToken cancellationToken)
    {
        IQueryable<OrderListRow> orders = OrdersAt(filter.Scope);
        orders = ForMerchant(orders, filter.Scope);
        if (filter.OrderId is not null)
        {
            orders = WithOrderId(orders, filter.Scope, filter.OrderId, filter.PosOrderId);
        }
        else
        {
            orders = InPeriod(orders, filter.Scope);
            orders = ForStore(orders, filter.Scope);
            orders = WithStatus(orders, filter.Status);
            orders = WithCause(orders, filter.Causes);
        }

        int totalCount = await orders.CountAsync(cancellationToken);

        List<OrderListRow> rows = await orders
            .OrderByDescending(order => order.CreatedAt)
            .ThenByDescending(order => order.OrderId)
            .Skip((filter.Page - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .ToListAsync(cancellationToken);

        return new OrderListPage(rows, totalCount);
    }

    public async Task<IReadOnlyList<OrderCount>> GetOrderCountsAsync(OrderScope scope, CancellationToken cancellationToken)
    {
        IQueryable<OrderListRow> orders = OrdersAt(scope);
        orders = InPeriod(orders, scope);
        orders = ForMerchant(orders, scope);
        orders = ForStore(orders, scope);

        List<OrderCount> counts = await orders
            .GroupBy(order => new { order.PosStoreId, order.StoreName, order.Status, order.IsStuck })
            .Select(group => new OrderCount(group.Key.PosStoreId, group.Key.StoreName, group.Key.Status, group.Key.IsStuck, group.Count()))
            .ToListAsync(cancellationToken);

        return counts;
    }

    public async Task<DateTimeOffset?> GetLatestOrderAtAsync(OrderScope scope, CancellationToken cancellationToken)
    {
        IQueryable<OrderListRow> orders = OrdersAt(scope);
        orders = ForMerchant(orders, scope);
        orders = ForStore(orders, scope);

        DateTimeOffset? latest = await orders.MaxAsync(order => (DateTimeOffset?)order.CreatedAt, cancellationToken);
        return latest;
    }

    public async Task<OrderListRow?> GetOrderAsync(OrderLookup lookup, CancellationToken cancellationToken)
    {
        int queuedStuckSeconds = (int)lookup.QueuedStuckMargin.TotalSeconds;
        int retryStuckSeconds = (int)lookup.RetryStuckMargin.TotalSeconds;

        OrderListRow? order = await context
            .OrderList(lookup.Now, queuedStuckSeconds, retryStuckSeconds)
            .Where(order => order.Platform == lookup.Platform && order.PlatformOrderId == lookup.PlatformOrderId)
            .SingleOrDefaultAsync(cancellationToken);

        return order;
    }

    public async Task<IReadOnlyList<OrderTimelineEvent>> GetOrderTimelineAsync(long orderId, CancellationToken cancellationToken)
    {
        List<OrderTimelineEvent> events = await context.OrderTimeline
            .Where(item => item.OrderId == orderId)
            .ToListAsync(cancellationToken);

        return events;
    }

    public async Task<IReadOnlyList<OrderPayload>> GetOrderPayloadsAsync(long orderId, CancellationToken cancellationToken)
    {
        List<OrderPayload> payloads = await context.OrderPayloads
            .Where(item => item.OrderId == orderId)
            .ToListAsync(cancellationToken);

        return payloads;
    }

    private IQueryable<OrderListRow> OrdersAt(OrderScope scope)
    {
        int queuedStuckSeconds = (int)scope.QueuedStuckMargin.TotalSeconds;
        int retryStuckSeconds = (int)scope.RetryStuckMargin.TotalSeconds;

        IQueryable<OrderListRow> orders = context
            .OrderList(scope.Now, queuedStuckSeconds, retryStuckSeconds)
            .Where(order => order.CreatedAt <= scope.Now);

        return orders;
    }

    private static IQueryable<OrderListRow> InPeriod(IQueryable<OrderListRow> orders, OrderScope scope)
    {
        return orders.Where(order => order.CreatedAt >= scope.From && order.CreatedAt < scope.To);
    }

    /// <summary>
    /// Every read keeps the merchant and platform, a search too, so one merchant never sees another's orders.
    /// </summary>
    private static IQueryable<OrderListRow> ForMerchant(IQueryable<OrderListRow> orders, OrderScope scope)
    {
        if (scope.MerchantNotSetUp)
        {
            orders = orders.Where(order => order.PosCustomerId == null);
        }

        if (scope.PosCustomerId is not null)
        {
            orders = orders.Where(order => order.PosCustomerId == scope.PosCustomerId);
        }

        if (scope.Platform is not null)
        {
            orders = orders.Where(order => order.Platform == scope.Platform);
        }

        return orders;
    }

    private static IQueryable<OrderListRow> ForStore(IQueryable<OrderListRow> orders, OrderScope scope)
    {
        if (scope.PosStoreId is not null)
        {
            orders = orders.Where(order => order.PosStoreId == scope.PosStoreId);
        }

        if (scope.PlatformStoreId is not null)
        {
            orders = orders.Where(order => order.PlatformStoreId == scope.PlatformStoreId);
        }

        return orders;
    }

    private static IQueryable<OrderListRow> WithStatus(IQueryable<OrderListRow> orders, StatusFilter? status)
    {
        if (status is null)
        {
            return orders;
        }

        return orders.Where(order => status.AnyOf.Contains(order.Status) || (status.Stuck && order.IsStuck) || (status.NotStuckOf.Contains(order.Status) && !order.IsStuck));
    }

    private static IQueryable<OrderListRow> WithCause(IQueryable<OrderListRow> orders, IReadOnlyList<string> causes)
    {
        if (causes.Count == 0)
        {
            return orders;
        }

        return orders.Where(order => order.ReasonCode != null && causes.Contains(order.ReasonCode));
    }

    /// <summary>
    /// Unique IDs match on any day; a short number repeats across stores and days, so it keeps both (OPS-2).
    /// </summary>
    private static IQueryable<OrderListRow> WithOrderId(IQueryable<OrderListRow> orders, OrderScope scope, string orderId, int? posOrderId)
    {
        IQueryable<OrderListRow> byShortNumber = orders.Where(order => order.PlatformShortOrderNumber == orderId);
        byShortNumber = InPeriod(byShortNumber, scope);
        byShortNumber = ForStore(byShortNumber, scope);

        IQueryable<OrderListRow> byId = orders.Where(order => order.PlatformOrderId == orderId);
        if (posOrderId is not null)
        {
            byId = orders.Where(order => order.PlatformOrderId == orderId || order.PosOrderId == posOrderId);
        }

        return byId.Union(byShortNumber);
    }
}
