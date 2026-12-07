using System.Text.Json.Serialization;

namespace OrderPlane.Functions.Models.Queues;

/// <summary>
/// The orders queue's message, stored first as the outbox row's body (ADR-0003 §4).
/// </summary>
public sealed record OrderMessageDto(
    [property: JsonPropertyName("platform")]
    string Platform,

    [property: JsonPropertyName("platformOrderId")]
    string PlatformOrderId,

    [property: JsonPropertyName("platformShortOrderNumber")]
    string? PlatformShortOrderNumber,

    [property: JsonPropertyName("processingType")]
    string ProcessingType
);
