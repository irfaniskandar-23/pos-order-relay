using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.UnitTests.Processing;

/// <summary>
/// Only a silent or broken POS counts against its breaker; a refusal says it's up but unwilling (ADR-0003 §9).
/// </summary>
public sealed class BreakerRulesTests
{
    private static readonly TimeSpan _interval = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan _max = TimeSpan.FromMinutes(15);

    [Fact]
    public void No_answer_is_down()
    {
        Assert.Equal(BreakerEffect.Down, BreakerRules.EffectOf(PosCall.NoAnswer, null));
    }

    [Theory]
    [InlineData(500)]
    [InlineData(502)]
    [InlineData(503)]
    public void A_server_error_is_down(int statusCode)
    {
        Assert.Equal(BreakerEffect.Down, BreakerRules.EffectOf(PosCall.Answered, statusCode));
    }

    [Theory]
    [InlineData(200)]
    [InlineData(201)]
    public void A_success_is_up(int statusCode)
    {
        Assert.Equal(BreakerEffect.Up, BreakerRules.EffectOf(PosCall.Answered, statusCode));
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(409)]
    [InlineData(422)]
    [InlineData(429)]
    public void A_refusal_changes_nothing(int statusCode)
    {
        Assert.Equal(BreakerEffect.None, BreakerRules.EffectOf(PosCall.Answered, statusCode));
    }

    [Fact]
    public void No_call_changes_nothing()
    {
        Assert.Equal(BreakerEffect.None, BreakerRules.EffectOf(PosCall.NotCalled, null));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(10, 5)]
    [InlineData(30, 15)]
    [InlineData(120, 15)]
    public void The_wait_is_half_the_outage_between_the_limits(int outageMinutes, int expectedMinutes)
    {
        TimeSpan wait = BreakerRules.NextHealthCheckWait(TimeSpan.FromMinutes(outageMinutes), _interval, _max);

        Assert.Equal(TimeSpan.FromMinutes(expectedMinutes), wait);
    }
}
