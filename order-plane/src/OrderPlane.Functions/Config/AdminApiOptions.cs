namespace OrderPlane.Functions.Config;

/// <summary>
/// Who may call the admin door (ADR-0022 §4). Unset means nobody may: every call gets 401.
/// </summary>
public sealed class AdminApiOptions
{
    public const string SectionName = "AdminApi";

    /// <summary>
    /// Our Entra directory; only its tokens pass.
    /// </summary>
    public string? TenantId { get; set; }

    /// <summary>
    /// The admin API's client ID, the <c>aud</c> of a v2.0 token.
    /// </summary>
    public string? Audience { get; set; }

    /// <summary>
    /// Development only: the AppHost's shared key that stands in for Entra (M4 design). Ignored elsewhere.
    /// </summary>
    public string? LocalSigningKey { get; set; }
}
