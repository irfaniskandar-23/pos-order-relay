namespace MockPos;

/// <summary>
/// How often the mock POS fails, and how late a timeout answers (M1.9 design).
/// </summary>
public sealed class MockPosOptions
{
    public const string SectionName = "MockPos";

    public OddsOptions Odds { get; set; } = new();

    public TimeSpan TimeoutDelay { get; set; }

    /// <summary>
    /// Guards the failure switches; empty means the switches don't exist (M2 design).
    /// </summary>
    public string? SwitchKey { get; set; }

    public static bool HasOdds(MockPosOptions options)
    {
        return options.Odds.TotalWeight() > 0;
    }
}

/// <summary>
/// Weights, not percentages: 80, 10, 10 and 8, 1, 1 roll the same.
/// </summary>
public sealed class OddsOptions
{
    public int Success { get; set; }

    public int Error { get; set; }

    public int Timeout { get; set; }

    public int TotalWeight()
    {
        return Success + Error + Timeout;
    }
}