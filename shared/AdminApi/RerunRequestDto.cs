using System.Text.Json.Serialization;

namespace AdminApi;

/// <summary>
/// The orders to re-run, at most <see cref="AdminRoutes.RerunBatchLimit"/> (ADR-0014 §4).
/// The names are pinned, so both apps agree whatever their serializer options.
/// </summary>
public sealed record RerunRequestDto(
    [property: JsonPropertyName("orders")]
    IReadOnlyList<OrderRefDto> Orders
);
