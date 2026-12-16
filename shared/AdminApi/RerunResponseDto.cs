namespace AdminApi;

/// <summary>
/// One result per distinct order asked for, in the order asked.
/// </summary>
public sealed record RerunResponseDto(
    IReadOnlyList<RerunResultDto> Results
);
