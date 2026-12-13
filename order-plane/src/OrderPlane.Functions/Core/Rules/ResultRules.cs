using OrderPlane.Functions.Core.Processing;

namespace OrderPlane.Functions.Core.Rules;

/// <summary>
/// Turns one POS answer into the order's status (ADR-0003 §7; 400 joins 422, M1.11a design).
/// </summary>
public static class ResultRules
{
    private const int TooManyRequests = 429;

    private const int Unauthorized = 401;

    private const int Forbidden = 403;

    private const int BadRequest = 400;

    private const int UnprocessableContent = 422;

    public static Decision Decide(PosAnswer answer)
    {
        if (answer.Call == PosCall.NoAnswer)
        {
            return NoAnswer(answer);
        }

        int statusCode = answer.StatusCode!.Value;
        if (statusCode >= 200 && statusCode < 300)
        {
            return Succeeded(answer.PosOrderId);
        }

        if (statusCode == TooManyRequests)
        {
            return new Decision(OrderStatus.RetryScheduled, ReasonCodes.RateLimited, UsesAttempt: false);
        }

        if (statusCode == Unauthorized || statusCode == Forbidden)
        {
            return new Decision(OrderStatus.RequireSetup, ReasonCodes.PosKeyRefused, UsesAttempt: false);
        }

        if (statusCode == BadRequest || statusCode == UnprocessableContent)
        {
            return new Decision(OrderStatus.Rejected, ReasonCodes.PosRejected, UsesAttempt: true);
        }

        return PosError();
    }

    private static Decision NoAnswer(PosAnswer answer)
    {
        if (answer.TimedOut)
        {
            return new Decision(OrderStatus.RetryScheduled, ReasonCodes.Timeout, UsesAttempt: true);
        }

        if (answer.NeverConnected)
        {
            return new Decision(OrderStatus.RetryScheduled, ReasonCodes.PosUnreachable, UsesAttempt: true);
        }

        return PosError();
    }

    /// <summary>
    /// A success that doesn't say which POS order it made can't be completed.
    /// </summary>
    private static Decision Succeeded(int? posOrderId)
    {
        if (posOrderId is null)
        {
            return PosError();
        }

        return new Decision(OrderStatus.Completed, null, UsesAttempt: true);
    }

    public static Decision PosError()
    {
        return new Decision(OrderStatus.RetryScheduled, ReasonCodes.PosError, UsesAttempt: true);
    }

    /// <summary>
    /// A failed try that brings the attempts to the limit ends the order as <c>FAILED</c> (ADR-0003 §7).
    /// </summary>
    public static Decision ApplyAttemptLimit(Decision decision, short attemptNumber, short limit)
    {
        if (decision.Status != OrderStatus.RetryScheduled || !decision.UsesAttempt)
        {
            return decision;
        }

        if (attemptNumber < limit)
        {
            return decision;
        }

        return decision with { Status = OrderStatus.Failed };
    }
}
