using System.Text.Json;
using System.Text.Json.Serialization;

namespace OrderPlane.Functions.Adapters.Platforms.Grab;

/// <summary>
/// The Submit Order fields the mapping reads; Grab's other fields are ignored.
/// <see href="https://developer.grab.com/docs/grabfood/api/v1-1-3"/>
/// </summary>
internal sealed record GrabOrderDto(
    [property: JsonPropertyName("orderID")]
    string? OrderId,

    [property: JsonPropertyName("currency")]
    GrabCurrencyDto? Currency,

    [property: JsonPropertyName("items")]
    IReadOnlyList<GrabItemDto?>? Items
);

internal sealed record GrabCurrencyDto(
    [property: JsonPropertyName("code")]
    string? Code,

    [property: JsonPropertyName("exponent")]
    int? Exponent
);

/// <summary>
/// One ordered item; <c>id</c> is the merchant's own item code, set when the menu is synced.
/// </summary>
internal sealed record GrabItemDto(
    [property: JsonPropertyName("id")]
    string? Id,

    [property: JsonPropertyName("quantity")]
    int? Quantity,

    [property: JsonPropertyName("price")]
    int? Price,

    [property: JsonPropertyName("specifications")]
    string? Specifications,

    [property: JsonPropertyName("modifiers")]
    IReadOnlyList<JsonElement>? Modifiers
);
