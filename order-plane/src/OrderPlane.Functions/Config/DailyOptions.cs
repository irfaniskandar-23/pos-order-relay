namespace OrderPlane.Functions.Config;

/// <summary>
/// The daily check's numbers (ADR-0003 §8, ORD-6, M2 design).
/// </summary>
public sealed class DailyOptions
{
    public const string SectionName = "Daily";

    /// <summary>
    /// Longer than the 45-second lease, so a running order is never Stuck (ADR-0003 §8).
    /// </summary>
    public TimeSpan QueuedStuckMargin { get; set; } = TimeSpan.FromMinutes(10);

    public TimeSpan RetryStuckMargin { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// A store above this share of failed orders for the day raises the alert.
    /// </summary>
    public double FailureRateThreshold { get; set; } = 0.02;

    /// <summary>
    /// The day the check counts runs midnight to midnight here, like the portal.
    /// </summary>
    public TimeSpan TimeZoneOffset { get; set; } = TimeSpan.FromHours(8);
}
