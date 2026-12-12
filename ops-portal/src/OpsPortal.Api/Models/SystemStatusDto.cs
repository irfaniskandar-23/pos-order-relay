namespace OpsPortal.Api.Models;

/// <summary>The System status bar (API contract, <c>GET /api/system-status</c>).</summary>
public sealed record SystemStatusDto(
    DateTimeOffset CountedAt,

    string TimeZone,

    DateTimeOffset? LastOrderReceivedAt,

    DateTimeOffset? LastOrderProcessedAt,

    int StoresWithPosDown
);
