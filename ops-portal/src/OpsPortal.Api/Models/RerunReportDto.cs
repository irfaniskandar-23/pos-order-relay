namespace OpsPortal.Api.Models;

/// <summary>What one confirmed re-run did: queued or skipped, not the final result, which shows on Refresh (ADR-0014 §4).</summary>
public sealed record RerunReportDto(
    Guid BatchId,

    int Queued,

    int Skipped,

    IReadOnlyList<RerunReportItemDto> Results
);

/// <summary>One order's outcome: <c>QUEUED</c> with its re-run number, or <c>SKIPPED</c> with why.</summary>
public sealed record RerunReportItemDto(
    string Platform,

    string PlatformOrderId,

    string Outcome,

    int? RerunNumber,

    string? Reason
);
