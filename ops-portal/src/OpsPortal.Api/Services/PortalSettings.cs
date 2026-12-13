namespace OpsPortal.Api.Services;

/// <summary>The portal's own settings, from the <c>Portal</c> section.</summary>
public sealed class PortalSettings
{
    public const string SectionName = "Portal";

    /// <summary>The zone for "today" and for every time shown (API contract, time zone).</summary>
    public string TimeZone { get; set; } = "Asia/Kuala_Lumpur";

    /// <summary>Same as the daily check's, so both count the same orders as Stuck (data model, ops schema).</summary>
    public TimeSpan QueuedStuckMargin { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Same as the daily check's, so both count the same orders as Stuck (data model, ops schema).</summary>
    public TimeSpan RetryStuckMargin { get; set; } = TimeSpan.FromMinutes(10);
}
