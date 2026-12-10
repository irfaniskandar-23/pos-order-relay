using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.UnitTests.Processing;

/// <summary>
/// Backoff with jitter, over minutes rather than hours (ADR-0003 §7, M2 design).
/// </summary>
public sealed class RetryScheduleTests
{
    private static readonly TimeSpan _first = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan _max = TimeSpan.FromMinutes(10);

    [Theory]
    [InlineData(1, 1.0)]
    [InlineData(2, 2.0)]
    [InlineData(3, 4.0)]
    [InlineData(4, 8.0)]
    [InlineData(5, 10.0)]
    [InlineData(9, 10.0)]
    [InlineData(200, 10.0)]
    public void The_wait_doubles_until_the_cap(short attemptNumber, double expectedMinutes)
    {
        TimeSpan delay = RetrySchedule.Delay(attemptNumber, _first, _max, 1.0);

        Assert.Equal(TimeSpan.FromMinutes(expectedMinutes), delay);
    }

    [Fact]
    public void Jitter_scales_the_wait()
    {
        TimeSpan delay = RetrySchedule.Delay(2, _first, _max, 0.8);

        Assert.Equal(TimeSpan.FromMinutes(1.6), delay);
    }

    [Theory]
    [InlineData(0.0, 0.8)]
    [InlineData(0.5, 1.0)]
    [InlineData(0.999999, 1.2)]
    public void Jitter_stays_between_0_8_and_1_2(double random, double expected)
    {
        Assert.Equal(expected, RetrySchedule.JitterFrom(random), 4);
    }

    [Fact]
    public void A_busy_pos_waits_its_own_time_plus_up_to_a_fifth()
    {
        TimeSpan wait = RetrySchedule.RateLimitedWait(TimeSpan.FromSeconds(30), RetrySchedule.ExtraFrom(0.5));

        Assert.Equal(TimeSpan.FromSeconds(33), wait);
    }
}
