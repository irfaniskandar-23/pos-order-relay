using OpsPortal.Api.Repositories;

namespace OpsPortal.ApiTests;

/// <summary>Answers from memory, so API tests need no database (ADR-0027 §7). Keeps the last filter and lookup it got.</summary>
internal sealed class FakeRelayRepository : IRelayRepository
{
    public SystemStatus Status { get; init; } = new();

    public IReadOnlyList<MerchantStore> Stores { get; init; } = [];

    public OrderListPage OrderPage { get; init; } = new([], 0);

    public IReadOnlyList<OrderCount> OrderCounts { get; init; } = [];

    public DateTimeOffset? LatestOrderAt { get; init; }

    public OrderListRow? Order { get; init; }

    public IReadOnlyList<OrderTimelineEvent> Timeline { get; init; } = [];

    public IReadOnlyList<OrderPayload> Payloads { get; init; } = [];

    public OrderListFilter? LastOrderFilter { get; private set; }

    public OrderLookup? LastLookup { get; private set; }

    public long LastTimelineOrderId { get; private set; }

    public long LastPayloadsOrderId { get; private set; }

    public Task<SystemStatus> GetSystemStatusAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(Status);
    }

    public Task<IReadOnlyList<MerchantStore>> GetStoresAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(Stores);
    }

    public Task<OrderListPage> GetOrderListAsync(OrderListFilter filter, CancellationToken cancellationToken)
    {
        LastOrderFilter = filter;
        return Task.FromResult(OrderPage);
    }

    public Task<IReadOnlyList<OrderCount>> GetOrderCountsAsync(OrderScope scope, CancellationToken cancellationToken)
    {
        return Task.FromResult(OrderCounts);
    }

    public Task<DateTimeOffset?> GetLatestOrderAtAsync(OrderScope scope, CancellationToken cancellationToken)
    {
        return Task.FromResult(LatestOrderAt);
    }

    public Task<OrderListRow?> GetOrderAsync(OrderLookup lookup, CancellationToken cancellationToken)
    {
        LastLookup = lookup;
        return Task.FromResult(Order);
    }

    public Task<IReadOnlyList<OrderTimelineEvent>> GetOrderTimelineAsync(long orderId, CancellationToken cancellationToken)
    {
        LastTimelineOrderId = orderId;
        return Task.FromResult(Timeline);
    }

    public Task<IReadOnlyList<OrderPayload>> GetOrderPayloadsAsync(long orderId, CancellationToken cancellationToken)
    {
        LastPayloadsOrderId = orderId;
        return Task.FromResult(Payloads);
    }
}
