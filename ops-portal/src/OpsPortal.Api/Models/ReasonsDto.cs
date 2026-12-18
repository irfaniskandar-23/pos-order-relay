namespace OpsPortal.Api.Models;

/// <summary>The reason filter's choices (API contract, <c>GET /api/reasons</c>).</summary>
public sealed record ReasonsDto(
    IReadOnlyList<ReasonDto> Reasons
);

/// <param name="Statuses">The Status filter's values this reason can appear under (screens spec, Filters).</param>
public sealed record ReasonDto(
    string Code,

    string Title,

    IReadOnlyList<string> Statuses
);
