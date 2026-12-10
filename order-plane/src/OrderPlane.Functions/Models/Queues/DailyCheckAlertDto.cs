using System.Text.Json.Serialization;

namespace OrderPlane.Functions.Models.Queues;

/// <summary>
/// The <c>daily-check-alerts</c> message: its arrival raises the alert, its body holds the counts (M2 design).
/// </summary>
public sealed record DailyCheckAlertDto(
    [property: JsonPropertyName("day")]
    string Day,

    [property: JsonPropertyName("stuckCount")]
    int StuckCount,

    [property: JsonPropertyName("storesAboveThreshold")]
    IReadOnlyList<StoreFailureRateDto> StoresAboveThreshold
);

public sealed record StoreFailureRateDto(
    [property: JsonPropertyName("platform")]
    string Platform,

    [property: JsonPropertyName("platformStoreId")]
    string PlatformStoreId,

    [property: JsonPropertyName("received")]
    int Received,

    [property: JsonPropertyName("failed")]
    int Failed
);
