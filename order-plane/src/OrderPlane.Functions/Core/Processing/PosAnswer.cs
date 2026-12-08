namespace OrderPlane.Functions.Core.Processing;

/// <summary>
/// What the POS said, in the core's words, or that it didn't answer (ADR-0003 §7).
/// </summary>
public sealed record PosAnswer(
    PosCall Call,

    int? StatusCode,

    int? PosOrderId,

    string? ErrorBody,

    bool TimedOut,

    TimeSpan? RetryAfter,

    DateTimeOffset? RetryAt,

    int DurationMs
)
{
    public static PosAnswer Answered(int statusCode, int? posOrderId, string? errorBody, int durationMs)
    {
        return new PosAnswer(PosCall.Answered, statusCode, posOrderId, errorBody, false, null, null, durationMs);
    }

    public static PosAnswer NoAnswer(bool timedOut, int durationMs)
    {
        return new PosAnswer(PosCall.NoAnswer, null, null, null, timedOut, null, null, durationMs);
    }
}
