namespace OrderPlane.Functions.Core.Rules;

/// <summary>
/// How long a parked order waits: exponential backoff with jitter, over minutes (ADR-0003 §7, M2 design).
/// </summary>
public static class RetrySchedule
{
    /// <summary>
    /// The wait after try <paramref name="attemptNumber"/>; <paramref name="jitter"/> is a factor between 0.8 and 1.2.
    /// </summary>
    public static TimeSpan Delay(short attemptNumber, TimeSpan first, TimeSpan max, double jitter)
    {
        int doublings = Math.Max(0, attemptNumber - 1);
        double backoffTicks = first.Ticks * Math.Pow(2, doublings);
        double cappedTicks = Math.Min(backoffTicks, max.Ticks);
        double jitteredTicks = cappedTicks * jitter;
        return TimeSpan.FromTicks((long)jitteredTicks);
    }

    /// <summary>
    /// A busy POS's own wait, plus <paramref name="extra"/> of it (0 to 0.2), so a backlog doesn't return at once.
    /// </summary>
    public static TimeSpan RateLimitedWait(TimeSpan retryAfter, double extra)
    {
        double waitTicks = retryAfter.Ticks * (1 + extra);
        return TimeSpan.FromTicks((long)waitTicks);
    }

    /// <summary>
    /// The 0.8 to 1.2 factor from a random number in [0, 1).
    /// </summary>
    public static double JitterFrom(double random)
    {
        return 0.8 + (random * 0.4);
    }

    /// <summary>
    /// The 0 to 0.2 extra from a random number in [0, 1).
    /// </summary>
    public static double ExtraFrom(double random)
    {
        return random * 0.2;
    }
}
