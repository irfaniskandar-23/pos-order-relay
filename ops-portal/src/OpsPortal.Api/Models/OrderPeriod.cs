namespace OpsPortal.Api.Models;

/// <summary>The periods the page offers, counted in the portal's time zone (API contract, <c>GET /api/orders</c>).</summary>
public enum OrderPeriod
{
    LastHour,
    Today,
    Yesterday,
    Last7Days,
}
