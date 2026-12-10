using OrderPlane.Functions.Core.Processing;

namespace OrderPlane.Functions.Core.Rules;

/// <summary>
/// What a POS answer does to its store's breaker (ADR-0003 §7, §9).
/// </summary>
public enum BreakerEffect
{
    None,
    Up,
    Down,
}

/// <summary>
/// The breaker's arithmetic: which answers mean "POS down", and the wait between health checks (ADR-0003 §9).
/// </summary>
public static class BreakerRules
{
    private const int FirstServerError = 500;

    public static BreakerEffect EffectOf(PosCall call, int? statusCode)
    {
        if (call == PosCall.NoAnswer)
        {
            return BreakerEffect.Down;
        }

        if (call != PosCall.Answered || statusCode is null)
        {
            return BreakerEffect.None;
        }

        if (statusCode.Value >= FirstServerError)
        {
            return BreakerEffect.Down;
        }

        if (statusCode.Value >= 200 && statusCode.Value < 300)
        {
            return BreakerEffect.Up;
        }

        return BreakerEffect.None;
    }

    /// <summary>
    /// Half the outage so far, kept between the two limits, so the wait grows with the outage (data model).
    /// </summary>
    public static TimeSpan NextHealthCheckWait(TimeSpan sinceOpened, TimeSpan interval, TimeSpan max)
    {
        TimeSpan half = sinceOpened / 2;
        if (half < interval)
        {
            return interval;
        }

        if (half > max)
        {
            return max;
        }

        return half;
    }
}
