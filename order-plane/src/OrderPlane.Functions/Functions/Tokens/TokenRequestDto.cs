using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace OrderPlane.Functions.Functions.Tokens;

/// <summary>
/// Grab's token request, a JSON body (ADR-0022 §1). 32 characters is Grab's limit for the ID and secret.
/// </summary>
public sealed class TokenRequestDto
{
    [Required]
    [JsonPropertyName("grant_type")]
    public string? GrantType { get; set; }

    [Required]
    [MaxLength(32)]
    [JsonPropertyName("client_id")]
    public string? ClientId { get; set; }

    [Required]
    [MaxLength(32)]
    [JsonPropertyName("client_secret")]
    public string? ClientSecret { get; set; }

    [JsonPropertyName("scope")]
    public string? Scope { get; set; }
}
