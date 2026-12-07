namespace OrderPlane.Functions.Config;

/// <summary>
/// One client allowed to ask for tokens, keyed by client ID (ADR-0022 §1). Only secret hashes are stored.
/// </summary>
public sealed class OAuthClient
{
    public const string SectionName = "OAuthClients";

    /// <summary>
    /// The platform code for the token's <c>platform</c> claim, such as <c>grab</c> (ADR-0007).
    /// </summary>
    public string Platform { get; set; } = "";

    /// <summary>
    /// SHA-256 of the current secret, in hex.
    /// </summary>
    public string SecretHash { get; set; } = "";

    /// <summary>
    /// SHA-256 of the old secret, set only during a rotation.
    /// </summary>
    public string? PreviousSecretHash { get; set; }

    /// <summary>
    /// Space-separated, as in OAuth's <c>scope</c>.
    /// </summary>
    public string AllowedScopes { get; set; } = "";
}
