using OpsPortal.Api.Models;
using OpsPortal.Api.Repositories;

namespace OpsPortal.Api.Services;

/// <summary>The only place that knows which statuses make each card (API contract, <c>GET /api/orders</c>).</summary>
public static class StatusGroups
{
    private const string InPos = "inPos";
    private const string NeedsAttention = "needsAttention";
    private const string Stuck = "stuck";
    private const string Retrying = "retrying";
    private const string Processing = "processing";

    private const string Received = "RECEIVED";
    private const string Queued = "QUEUED";
    private const string RetryScheduled = "RETRY_SCHEDULED";
    private const string Completed = "COMPLETED";
    private const string Rejected = "REJECTED";
    private const string RequireSetup = "REQUIRE_SETUP";
    private const string Failed = "FAILED";

    private const int TopStores = 5;

    private static readonly string[] _groups = [InPos, NeedsAttention, Stuck, Retrying, Processing];

    private static readonly string[] _statuses = [Received, Queued, RetryScheduled, Completed, Rejected, RequireSetup, Failed];

    private static readonly string[] _attentionStatuses = [Failed, Rejected, RequireSetup];

    private static readonly string[] _filterOrder = [Processing, Retrying, InPos, NeedsAttention, Failed, Rejected, RequireSetup, Stuck];

    public static bool IsKnown(string value)
    {
        return _groups.Contains(value) || _statuses.Contains(value);
    }

    /// <summary>The union of the chosen groups and statuses, or <c>null</c> when none is chosen.</summary>
    public static StatusFilter? FilterFor(IReadOnlyList<string> values)
    {
        if (values.Count == 0)
        {
            return null;
        }

        List<string> anyOf = [];
        List<string> notStuckOf = [];
        bool stuck = false;

        foreach (string value in values)
        {
            switch (value)
            {
                case InPos:
                    anyOf.Add(Completed);
                    break;
                case NeedsAttention:
                    anyOf.AddRange(_attentionStatuses);
                    stuck = true;
                    break;
                case Stuck:
                    stuck = true;
                    break;
                case Retrying:
                    notStuckOf.Add(RetryScheduled);
                    break;
                case Processing:
                    notStuckOf.Add(Received);
                    notStuckOf.Add(Queued);
                    break;
                default:
                    anyOf.Add(value);
                    break;
            }
        }

        return new StatusFilter(anyOf, notStuckOf, stuck);
    }

    /// <summary>The Status filter's values that can list an order whose reason explains one of these statuses.</summary>
    public static IReadOnlyList<string> ValuesFor(IReadOnlyList<string> explained)
    {
        List<string> values = [];
        foreach (string value in _filterOrder)
        {
            string[] statuses = StatusesOf(value);
            bool fits = statuses.Intersect(explained).Any();
            if (fits)
            {
                values.Add(value);
            }
        }

        return values;
    }

    /// <summary>The statuses an order under this filter value can have; stuck orders are late queued or retrying ones.</summary>
    private static string[] StatusesOf(string value)
    {
        switch (value)
        {
            case Processing:
                return [Received, Queued];
            case Retrying:
                return [RetryScheduled];
            case InPos:
                return [Completed];
            case NeedsAttention:
                return [.. _attentionStatuses, Queued, RetryScheduled];
            case Stuck:
                return [Queued, RetryScheduled];
            default:
                return [value];
        }
    }

    public static OrderCardsDto CardsFrom(IReadOnlyList<OrderCount> counts)
    {
        int received = 0;
        int inPos = 0;
        int needsAttention = 0;
        int stuck = 0;
        int retrying = 0;
        int processing = 0;
        Dictionary<Guid, StoreNeedingAttentionDto> stores = [];

        foreach (OrderCount count in counts)
        {
            received += count.Count;

            if (count.Status == Completed)
            {
                inPos += count.Count;
            }

            if (count.IsStuck)
            {
                stuck += count.Count;
            }

            if (count.Status == RetryScheduled && !count.IsStuck)
            {
                retrying += count.Count;
            }

            if ((count.Status == Received || count.Status == Queued) && !count.IsStuck)
            {
                processing += count.Count;
            }

            if (_attentionStatuses.Contains(count.Status) || count.IsStuck)
            {
                needsAttention += count.Count;
                AddToStore(stores, count);
            }
        }

        var topStores = stores.Values
            .OrderByDescending(store => store.Count)
            .ThenBy(store => store.Name)
            .Take(TopStores)
            .ToList();

        return new OrderCardsDto(received, inPos, needsAttention, stuck, retrying, processing, topStores);
    }

    private static void AddToStore(Dictionary<Guid, StoreNeedingAttentionDto> stores, OrderCount count)
    {
        if (count.PosStoreId is null)
        {
            return;
        }

        Guid storeId = count.PosStoreId.Value;
        int soFar = 0;
        if (stores.TryGetValue(storeId, out StoreNeedingAttentionDto? store))
        {
            soFar = store.Count;
        }

        stores[storeId] = new StoreNeedingAttentionDto(storeId, count.StoreName ?? "", soFar + count.Count);
    }
}
