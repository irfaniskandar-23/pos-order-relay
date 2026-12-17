using System.Text.Json.Serialization;

namespace AdminApi;

/// <summary>
/// One result per distinct order asked for, in the order asked.
/// </summary>
public sealed record RerunResponseDto(
    [property: JsonPropertyName("results")]
    IReadOnlyList<RerunResultDto> Results
);
