namespace DemoData;

/// <summary>
/// The Malaysian day being seeded, as UTC times; before 09:00 it's yesterday (M5 design).
/// </summary>
public sealed record DemoDayWindow(
    DateOnly Day,

    DateTimeOffset DayStart,

    DateTimeOffset DayEnd,

    DateTimeOffset OpensAt,

    DateTimeOffset ClosesAt,

    bool IsToday
);
