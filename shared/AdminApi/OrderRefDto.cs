using System.Text.Json.Serialization;

namespace AdminApi;

/// <summary>
/// One order by its two parts, never the joined key (data model, Identity).
/// </summary>
public sealed record OrderRefDto(
    [property: JsonPropertyName("platform")]
    string Platform,

    [property: JsonPropertyName("platformOrderId")]
    string PlatformOrderId
);
