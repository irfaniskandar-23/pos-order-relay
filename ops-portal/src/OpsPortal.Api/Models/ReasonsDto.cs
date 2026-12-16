namespace OpsPortal.Api.Models;

/// <summary>The reason filter's choices (API contract, <c>GET /api/reasons</c>).</summary>
public sealed record ReasonsDto(
    IReadOnlyList<ReasonDto> Reasons
);

public sealed record ReasonDto(
    string Code,

    string Title
);
