namespace OrderPlane.Functions.Core.Recovery;

/// <summary>
/// What the daily check found: Stuck orders now, and stores whose day went badly (ORD-6).
/// </summary>
public sealed record DailyCheckFindings(
    DateOnly Day,

    int StuckCount,

    IReadOnlyList<StoreFailureRate> StoresAboveThreshold
);
