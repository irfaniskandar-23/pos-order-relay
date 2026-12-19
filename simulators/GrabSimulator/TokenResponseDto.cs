using System.Text.Json.Serialization;

namespace GrabSimulator;

public sealed record TokenResponseDto(
    [property: JsonPropertyName("access_token")]
    string AccessToken
);
