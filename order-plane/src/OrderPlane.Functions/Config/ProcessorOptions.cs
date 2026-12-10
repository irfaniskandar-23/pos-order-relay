namespace OrderPlane.Functions.Config;

/// <summary>
/// The processor's numbers; provisional until open question Q7 settles them (M1.11a, M2 designs).
/// </summary>
public sealed class ProcessorOptions
{
    public const string SectionName = "Processor";

    /// <summary>
    /// Longer than three POS calls, shorter than the queue's 60-second message lock (ADR-0003 §6).
    /// </summary>
    public TimeSpan Lease { get; set; } = TimeSpan.FromSeconds(45);

    public TimeSpan PosCallTimeout { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan FirstRetryDelay { get; set; } = TimeSpan.FromMinutes(1);

    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The failed try that reaches this count makes the order <c>FAILED</c> (ADR-0003 §7).
    /// </summary>
    public short AttemptLimit { get; set; } = 5;

    /// <summary>
    /// "POS down" results in a row that open a POS store's breaker (ADR-0003 §9).
    /// </summary>
    public short BreakerThreshold { get; set; } = 5;

    public TimeSpan HealthCheckInterval { get; set; } = TimeSpan.FromMinutes(1);

    public TimeSpan MaxHealthCheckInterval { get; set; } = TimeSpan.FromMinutes(15);
}
