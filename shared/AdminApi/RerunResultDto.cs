using System.Text.Json.Serialization;

namespace AdminApi;

/// <summary>
/// Queued with its re-run number, or skipped with the reason (PRD ORD-5).
/// </summary>
public sealed record RerunResultDto(
    [property: JsonPropertyName("platform")]
    string Platform,

    [property: JsonPropertyName("platformOrderId")]
    string PlatformOrderId,

    [property: JsonPropertyName("outcome")]
    string Outcome,

    [property: JsonPropertyName("rerunNumber")]
    int? RerunNumber,

    [property: JsonPropertyName("reason")]
    string? Reason
);
