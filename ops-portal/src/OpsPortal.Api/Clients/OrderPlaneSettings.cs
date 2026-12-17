namespace OpsPortal.Api.Clients;

/// <summary>Where the order plane's admin door is, and how the portal proves who it is there (ADR-0022 §4).</summary>
public sealed class OrderPlaneSettings
{
    public const string SectionName = "OrderPlane";

    /// <summary>The order plane's address; under Aspire, its service name.</summary>
    public string BaseUrl { get; set; } = "";

    /// <summary>The admin API's client ID: tokens are asked for <c>api://{id}/.default</c>.</summary>
    public string AdminApiClientId { get; set; } = "";

    /// <summary>The portal's user-assigned managed identity, which holds <c>Orders.Admin</c>.</summary>
    public string? IdentityClientId { get; set; }

    /// <summary>Development only: the AppHost's shared key that stands in for Entra (M4 design).</summary>
    public string? LocalSigningKey { get; set; }
}
