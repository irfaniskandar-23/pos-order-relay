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

    bool NeverConnected,

    TimeSpan? RetryAfter,

    DateTimeOffset? RetryAt,

    int DurationMs
)
{
    public static PosAnswer Answered(int statusCode, int? posOrderId, string? errorBody, int durationMs)
    {
        return new PosAnswer(PosCall.Answered, statusCode, posOrderId, errorBody, false, false, null, null, durationMs);
    }

    public static PosAnswer NoAnswer(bool timedOut, int durationMs)
    {
        return new PosAnswer(PosCall.NoAnswer, null, null, null, timedOut, false, null, null, durationMs);
    }

    /// <summary>
    /// The address wasn't found, the connection was refused, or the secure handshake failed.
    /// </summary>
    public static PosAnswer NotConnected(int durationMs)
    {
        return new PosAnswer(PosCall.NoAnswer, null, null, null, false, true, null, null, durationMs);
    }
}
