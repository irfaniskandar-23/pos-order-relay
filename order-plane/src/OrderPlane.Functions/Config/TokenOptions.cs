using System.ComponentModel.DataAnnotations;

namespace OrderPlane.Functions.Config;

/// <summary>
/// The token settings (ADR-0022 §1). Everything but <see cref="SigningKey"/> is readable inside every token.
/// </summary>
public sealed class TokenOptions
{
    public const string SectionName = "Tokens";

    /// <summary>
    /// The order plane's own base URL, so a laptop's tokens never pass a live check.
    /// </summary>
    [Required(ErrorMessage = $"{SectionName}:{nameof(Issuer)} is required.")]
    public string Issuer { get; set; } = "";

    /// <summary>
    /// The webhook API's identifier.
    /// </summary>
    [Required(ErrorMessage = $"{SectionName}:{nameof(Audience)} is required.")]
    public string Audience { get; set; } = "";

    public TimeSpan Lifetime { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    /// RSA private key in PEM, from the Key Vault secret <c>Tokens--SigningKey</c>. Unset in Development.
    /// </summary>
    public string? SigningKey { get; set; }
}
