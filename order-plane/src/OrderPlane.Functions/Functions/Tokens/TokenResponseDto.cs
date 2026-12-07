using System.Text.Json.Serialization;

namespace OrderPlane.Functions.Functions.Tokens;

/// <summary>
/// What Grab expects back (ADR-0022 §1).
/// </summary>
public sealed record TokenResponseDto(
    [property: JsonPropertyName("access_token")]
    string AccessToken,

    [property: JsonPropertyName("token_type")]
    string TokenType,

    [property: JsonPropertyName("expires_in")]
    int ExpiresIn
);

/// <summary>
/// OAuth's error reply: one code, nothing else.
/// <see href="https://www.rfc-editor.org/rfc/rfc6749#section-5.2"/>
/// </summary>
public sealed record TokenErrorDto(
    [property: JsonPropertyName("error")]
    string Error
);
