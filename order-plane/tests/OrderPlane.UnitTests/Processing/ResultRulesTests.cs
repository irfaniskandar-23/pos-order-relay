using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.UnitTests.Processing;

/// <summary>
/// Every POS answer ends in one status, reason and attempt rule (ADR-0003 §7, M1.11a design).
/// </summary>
public sealed class ResultRulesTests
{
    [Theory]
    [InlineData(201, OrderStatus.Completed, null, true)]
    [InlineData(200, OrderStatus.Completed, null, true)]
    [InlineData(500, OrderStatus.RetryScheduled, ReasonCodes.PosError, true)]
    [InlineData(503, OrderStatus.RetryScheduled, ReasonCodes.PosError, true)]
    [InlineData(429, OrderStatus.RetryScheduled, ReasonCodes.RateLimited, false)]
    [InlineData(401, OrderStatus.RequireSetup, ReasonCodes.PosKeyRefused, false)]
    [InlineData(403, OrderStatus.RequireSetup, ReasonCodes.PosKeyRefused, false)]
    [InlineData(400, OrderStatus.Rejected, ReasonCodes.PosRejected, true)]
    [InlineData(422, OrderStatus.Rejected, ReasonCodes.PosRejected, true)]
    [InlineData(409, OrderStatus.RetryScheduled, ReasonCodes.PosError, true)]
    [InlineData(302, OrderStatus.RetryScheduled, ReasonCodes.PosError, true)]
    public void An_answer_decides_the_status(int statusCode, OrderStatus status, string? reasonCode, bool usesAttempt)
    {
        var answer = PosAnswer.Answered(statusCode, 123456, null, 40);

        Decision decision = ResultRules.Decide(answer);

        Assert.Equal(new Decision(status, reasonCode, usesAttempt), decision);
    }

    [Fact]
    public void A_success_without_a_pos_number_is_a_pos_error()
    {
        var answer = PosAnswer.Answered(201, null, "{}", 40);

        Decision decision = ResultRules.Decide(answer);

        Assert.Equal(new Decision(OrderStatus.RetryScheduled, ReasonCodes.PosError, true), decision);
    }

    [Theory]
    [InlineData(true, ReasonCodes.Timeout)]
    [InlineData(false, ReasonCodes.PosError)]
    public void No_answer_is_parked_and_uses_an_attempt(bool timedOut, string reasonCode)
    {
        var answer = PosAnswer.NoAnswer(timedOut, 3000);

        Decision decision = ResultRules.Decide(answer);

        Assert.Equal(new Decision(OrderStatus.RetryScheduled, reasonCode, true), decision);
    }

    [Fact]
    public void A_call_that_never_connects_is_unreachable_and_uses_an_attempt()
    {
        var answer = PosAnswer.NotConnected(3000);

        Decision decision = ResultRules.Decide(answer);

        Assert.Equal(new Decision(OrderStatus.RetryScheduled, ReasonCodes.PosUnreachable, true), decision);
    }

    [Theory]
    [InlineData(ReasonCodes.PosError)]
    [InlineData(ReasonCodes.Timeout)]
    [InlineData(ReasonCodes.PosUnreachable)]
    public void The_try_that_reaches_the_limit_fails_the_order(string reasonCode)
    {
        Decision parked = new(OrderStatus.RetryScheduled, reasonCode, true);

        Decision decision = ResultRules.ApplyAttemptLimit(parked, 5, 5);

        Assert.Equal(new Decision(OrderStatus.Failed, reasonCode, true), decision);
    }

    [Fact]
    public void A_try_below_the_limit_stays_parked()
    {
        Decision parked = ResultRules.PosError();

        Decision decision = ResultRules.ApplyAttemptLimit(parked, 4, 5);

        Assert.Equal(parked, decision);
    }

    [Fact]
    public void A_busy_pos_never_fails_the_order()
    {
        Decision busy = new(OrderStatus.RetryScheduled, ReasonCodes.RateLimited, false);

        Decision decision = ResultRules.ApplyAttemptLimit(busy, 9, 5);

        Assert.Equal(busy, decision);
    }

    [Fact]
    public void A_rejection_on_the_last_try_stays_rejected()
    {
        Decision rejected = new(OrderStatus.Rejected, ReasonCodes.PosRejected, true);

        Decision decision = ResultRules.ApplyAttemptLimit(rejected, 5, 5);

        Assert.Equal(rejected, decision);
    }
}
