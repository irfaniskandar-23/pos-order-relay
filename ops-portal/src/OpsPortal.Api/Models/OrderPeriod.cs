using System.Text.Json.Serialization;

namespace OpsPortal.Api.Models;

/// <summary>
/// The periods the page offers, counted in the portal's time zone (API contract, <c>GET /api/orders</c>).
/// Named as in the URL, so the page's generated types match it.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<OrderPeriod>))]
public enum OrderPeriod
{
    [JsonStringEnumMemberName("lastHour")]
    LastHour,

    [JsonStringEnumMemberName("today")]
    Today,

    [JsonStringEnumMemberName("yesterday")]
    Yesterday,

    [JsonStringEnumMemberName("last7Days")]
    Last7Days,
}
