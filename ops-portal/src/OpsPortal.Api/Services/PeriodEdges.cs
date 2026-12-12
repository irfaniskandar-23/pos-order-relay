namespace OpsPortal.Api.Services;

/// <summary>A period in UTC: <c>From</c> inclusive, <c>To</c> exclusive (API contract, time zone).</summary>
public sealed record PeriodEdges(
    DateTimeOffset From,

    DateTimeOffset To
);
