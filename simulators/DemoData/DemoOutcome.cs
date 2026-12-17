namespace DemoData;

/// <summary>
/// Where a seeded order's story ends, one per status the page shows (M5 design).
/// </summary>
public enum DemoOutcome
{
    InPos,
    Failed,
    Rejected,
    WaitingForSetup,
    Retrying,
    Stuck,
}
