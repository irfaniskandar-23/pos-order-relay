using OpsPortal.Api.Models;
using OpsPortal.Api.Repositories;

namespace OpsPortal.Api.Services;

/// <summary>Turns the page's filters into the period and the store scope, the same for the table and a bulk re-run's selection.</summary>
public static class OrderScopes
{
    public static PeriodEdges EdgesOf(OrdersRequestDto request, DateTimeOffset countedAt, BusinessDay businessDay)
    {
        if (request.Date is not null)
        {
            return businessDay.EdgesOf(request.Date.Value);
        }

        return businessDay.EdgesOf(request.Period, countedAt);
    }

    public static OrderScope ScopeOf(OrdersRequestDto request, DateTimeOffset countedAt, PeriodEdges edges, PortalSettings portal)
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

    public static int? MerchantIdOf(string? merchant)
    {
        if (int.TryParse(merchant, out int merchantId))
        {
            return merchantId;
        }

        return null;
    }
}
