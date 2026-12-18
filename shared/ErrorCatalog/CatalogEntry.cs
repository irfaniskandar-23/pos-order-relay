namespace ErrorCatalog;

/// <summary>
/// One reason code's words for support staff (PRD CAT-1).
/// </summary>
/// <param name="Statuses">Order statuses the code can explain, checked by order plane tests (ADR-0024 §3).</param>
public sealed record CatalogEntry(
    string Title,

    string Explanation,

    IReadOnlyList<string> LikelyCauses,

    WhoFixes WhoFixes,

    Rerun Rerun,

    string Action,

    IReadOnlyList<string> Statuses
);
