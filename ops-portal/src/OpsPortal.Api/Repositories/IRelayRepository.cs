namespace OpsPortal.Api.Repositories;

/// <summary>Everything the page reads from the relay database, one method per question.</summary>
public interface IRelayRepository
{
    Task<SystemStatus> GetSystemStatusAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<MerchantStore>> GetStoresAsync(CancellationToken cancellationToken);

    Task<OrderListPage> GetOrderListAsync(OrderListFilter filter, CancellationToken cancellationToken);

    Task<IReadOnlyList<OrderCount>> GetOrderCountsAsync(OrderScope scope, CancellationToken cancellationToken);

    /// <summary>The newest order for the scope's store, of any age, ignoring the period.</summary>
    Task<DateTimeOffset?> GetLatestOrderAtAsync(OrderScope scope, CancellationToken cancellationToken);

    Task<OrderListRow?> GetOrderAsync(OrderLookup lookup, CancellationToken cancellationToken);

    /// <summary>The order's events, in no particular order: the service sorts them.</summary>
    Task<IReadOnlyList<OrderTimelineEvent>> GetOrderTimelineAsync(long orderId, CancellationToken cancellationToken);

    /// <summary>Every payload the platform sent for the order, raw: the caller masks them.</summary>
    Task<IReadOnlyList<OrderPayload>> GetOrderPayloadsAsync(long orderId, CancellationToken cancellationToken);
}
