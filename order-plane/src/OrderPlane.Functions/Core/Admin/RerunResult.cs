namespace OrderPlane.Functions.Core.Admin;

/// <summary>
/// Queued with the order's new re-run number, or skipped with why (PRD ORD-5).
/// </summary>
public sealed record RerunResult(
    RerunTarget Order,

    bool IsQueued,

    short? RerunNumber,

    string? Reason
);
