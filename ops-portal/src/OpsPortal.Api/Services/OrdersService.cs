using ErrorCatalog;
using Microsoft.Extensions.Options;
using OpsPortal.Api.Models;
using OpsPortal.Api.Repositories;

namespace OpsPortal.Api.Services;

/// <summary>The cards and one page of the table, all counted at one moment (API contract, <c>countedAt</c>).</summary>
public sealed class OrdersService(
    IRelayRepository repository,
    TimeProvider timeProvider,
    IOptions<PortalSettings> settings,
    Catalog catalog) : IOrdersService
{
    public async Task<OrdersDto> GetAsync(OrdersRequestDto request, CancellationToken cancellationToken)
    {
        PortalSettings portal = settings.Value;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(portal.TimeZone);
        var businessDay = new BusinessDay(zone);

        DateTimeOffset countedAt = CountedAt(request);
        PeriodEdges edges = Edges(request, countedAt, businessDay);
        OrderScope scope = Scope(request, countedAt, edges, portal);

        StatusFilter? status = StatusGroups.FilterFor(request.Status);
        int? posOrderId = PosOrderIdOf(request.OrderId);
        var filter = new OrderListFilter(scope, status, request.Cause, request.OrderId, posOrderId, request.Page, request.PageSize);

        OrderListPage page = await repository.GetOrderListAsync(filter, cancellationToken);
        IReadOnlyList<OrderCount> counts = await repository.GetOrderCountsAsync(scope, cancellationToken);
        OrderCardsDto cards = StatusGroups.CardsFrom(counts);
        DateOnly? latestDay = await LatestDayWithOrdersAsync(cards, scope, businessDay, cancellationToken);
        OrderFiltersDto filters = await FiltersAsync(request, edges, cancellationToken);

        PageDto<OrderRowDto> orders = ToPage(page, request);
        return new OrdersDto(countedAt, portal.TimeZone, filters, cards, orders, latestDay);
    }

    private DateTimeOffset CountedAt(OrdersRequestDto request)
    {
        if (request.CountedAt is not null)
        {
            return request.CountedAt.Value.ToUniversalTime();
        }

        return timeProvider.GetUtcNow();
    }

    private static PeriodEdges Edges(OrdersRequestDto request, DateTimeOffset countedAt, BusinessDay businessDay)
    {
        if (request.Date is not null)
        {
            return businessDay.EdgesOf(request.Date.Value);
        }

        return businessDay.EdgesOf(request.Period, countedAt);
    }

    private static OrderScope Scope(OrdersRequestDto request, DateTimeOffset countedAt, PeriodEdges edges, PortalSettings portal)
    {
        int? posCustomerId = MerchantIdOf(request.Merchant);
        bool merchantNotSetUp = request.Merchant == OrdersRequestDto.NotSetUp;

        return new OrderScope(
            countedAt,
            portal.QueuedStuckMargin,
            portal.RetryStuckMargin,
            edges.From,
            edges.To,
            posCustomerId,
            merchantNotSetUp,
            request.Store,
            request.Platform,
            request.PlatformStoreId);
    }

    private static int? MerchantIdOf(string? merchant)
    {
        if (int.TryParse(merchant, out int merchantId))
        {
            return merchantId;
        }

        return null;
    }

    private static int? PosOrderIdOf(string? orderId)
    {
        if (int.TryParse(orderId, out int posOrderId))
        {
            return posOrderId;
        }

        return null;
    }

    /// <summary>Set only when the period is empty, so the page can point to a day that has orders (PRD OPS-4).</summary>
    private async Task<DateOnly?> LatestDayWithOrdersAsync(OrderCardsDto cards, OrderScope scope, BusinessDay businessDay, CancellationToken cancellationToken)
    {
        if (cards.Received > 0)
        {
            return null;
        }

        DateTimeOffset? latest = await repository.GetLatestOrderAtAsync(scope, cancellationToken);
        if (latest is null)
        {
            return null;
        }

        return businessDay.DateOf(latest.Value);
    }

    private async Task<OrderFiltersDto> FiltersAsync(OrdersRequestDto request, PeriodEdges edges, CancellationToken cancellationToken)
    {
        MerchantFilterDto? merchant = null;
        StoreFilterDto? store = null;
        int? merchantId = MerchantIdOf(request.Merchant);

        if (merchantId is not null)
        {
            IReadOnlyList<MerchantStore> stores = await repository.GetStoresAsync(cancellationToken);
            merchant = new MerchantFilterDto(merchantId.Value, MerchantNameOf(stores, merchantId.Value));

            if (request.Store is not null)
            {
                store = new StoreFilterDto(request.Store.Value, StoreNameOf(stores, request.Store.Value));
            }
        }

        return new OrderFiltersDto(
            edges.From,
            edges.To,
            merchant,
            store,
            request.Platform,
            request.PlatformStoreId,
            request.Status,
            request.Cause,
            request.OrderId);
    }

    private static string? MerchantNameOf(IReadOnlyList<MerchantStore> stores, int merchantId)
    {
        MerchantStore? found = stores.FirstOrDefault(store => store.PosCustomerId == merchantId);
        return found?.MerchantName;
    }

    private static string? StoreNameOf(IReadOnlyList<MerchantStore> stores, Guid storeId)
    {
        MerchantStore? found = stores.FirstOrDefault(store => store.PosStoreId == storeId);
        return found?.StoreName;
    }

    private PageDto<OrderRowDto> ToPage(OrderListPage page, OrdersRequestDto request)
    {
        var items = page.Rows
            .Select(ToRow)
            .ToList();

        int totalPages = (page.TotalCount + request.PageSize - 1) / request.PageSize;
        return new PageDto<OrderRowDto>(items, request.Page, request.PageSize, page.TotalCount, totalPages);
    }

    private OrderRowDto ToRow(OrderListRow row)
    {
        string? reasonTitle = ReasonTitleOf(row.ReasonCode);

        return new OrderRowDto(
            row.Platform,
            row.PlatformOrderId,
            row.PlatformShortOrderNumber,
            row.StoreName,
            row.PlatformStoreId,
            row.CreatedAt,
            row.Status,
            row.IsStuck,
            row.ReasonCode,
            reasonTitle);
    }

    /// <summary>The catalog's title for the Reason column (PRD OPS-4); an unknown code gets "Unclassified" (PRD CAT-2).</summary>
    private string? ReasonTitleOf(string? reasonCode)
    {
        if (reasonCode is null)
        {
            return null;
        }

        CatalogEntry entry = catalog.Find(reasonCode);
        return entry.Title;
    }
}
