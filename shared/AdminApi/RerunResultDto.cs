namespace AdminApi;

/// <summary>
/// Queued with its re-run number, or skipped with the reason (PRD ORD-5).
/// </summary>
public sealed record RerunResultDto(
    string Platform,

    string PlatformOrderId,

    string Outcome,

    int? RerunNumber,

    string? Reason
);
