namespace OrderPlane.Functions.Config;

/// <summary>
/// The processor's numbers; provisional until open question Q7 settles them in M2 (M1.11a design).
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
}
