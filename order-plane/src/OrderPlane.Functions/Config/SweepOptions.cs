namespace OrderPlane.Functions.Config;

/// <summary>
/// The outbox sweep's timing (ADR-0003 §5, M2 design).
/// </summary>
public sealed class SweepOptions
{
    public const string SectionName = "Sweep";

    /// <summary>
    /// A younger row is still its writer's to send, so the sweep doesn't race it.
    /// </summary>
    public TimeSpan MinimumAge { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long a sweep request stays hidden, giving the queue time to recover.
    /// </summary>
    public TimeSpan RequestDelay { get; set; } = TimeSpan.FromMinutes(1);
}
