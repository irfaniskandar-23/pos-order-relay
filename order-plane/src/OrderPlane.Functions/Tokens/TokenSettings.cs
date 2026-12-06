namespace OrderPlane.Functions.Tokens;

// The token's fixed claims and lifetime (ADR-0022 §1), from the "Tokens" configuration section.
public sealed class TokenSettings
{
    public const string Section = "Tokens";

    // The order plane's base URL: the token's iss claim.
    public string Issuer { get; set; } = "";

    // The webhook API's identifier: the token's aud claim.
    public string Audience { get; set; } = "";

    public TimeSpan Lifetime { get; set; } = TimeSpan.FromHours(1);
}
