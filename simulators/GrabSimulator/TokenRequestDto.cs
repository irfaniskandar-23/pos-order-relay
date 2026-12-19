using System.Text.Json.Serialization;

namespace GrabSimulator;

/// <summary>
/// Grab's token request, client credentials grant (ADR-0022 §1).
/// </summary>
public sealed record TokenRequestDto(
    [property: JsonPropertyName("client_id")]
    string ClientId,

    [property: JsonPropertyName("client_secret")]
    string ClientSecret,

    [property: JsonPropertyName("grant_type")]
    string GrantType,

    [property: JsonPropertyName("scope")]
    string Scope
);
