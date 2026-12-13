namespace ErrorCatalog;

/// <summary>
/// One reason code's words for support staff (PRD CAT-1).
/// </summary>
public sealed record CatalogEntry(
    string Title,

    string Explanation,

    IReadOnlyList<string> LikelyCauses,

    WhoFixes WhoFixes,

    Rerun Rerun,

    string Action
);
