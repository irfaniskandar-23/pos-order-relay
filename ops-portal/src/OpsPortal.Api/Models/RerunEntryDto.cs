namespace OpsPortal.Api.Models;

/// <summary>One re-run from the audit log, shown as "re-run by an admin": nobody's ID leaves the server.</summary>
public sealed record RerunEntryDto(
    DateTimeOffset At,

    string Outcome,

    int? RerunNumber,

    string? Reason
);
