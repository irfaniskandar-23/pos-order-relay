namespace OpsPortal.Api.Middleware;

/// <summary>Who is admin, and whether anyone else may read: app settings, not a table (ADR-0023 §2).</summary>
public sealed class AccessSettings
{
    public const string SectionName = "Access";

    public string[] AdminUserIds { get; set; } = [];

    public bool AllowPublicReviewers { get; set; } = true;
}
