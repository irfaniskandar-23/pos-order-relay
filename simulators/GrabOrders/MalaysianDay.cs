namespace GrabOrders;

/// <summary>
/// The demo's day: midnight to midnight in Malaysia, which has no daylight saving.
/// </summary>
public static class MalaysianDay
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(8);

    public static DateOnly Of(DateTimeOffset now)
    {
        DateTimeOffset local = now.ToOffset(Offset);
        return DateOnly.FromDateTime(local.DateTime);
    }
}
