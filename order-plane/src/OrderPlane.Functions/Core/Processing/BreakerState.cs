namespace OrderPlane.Functions.Core.Processing;

/// <summary>
/// A POS store's breaker: open, since when, and when its next health check is due (ADR-0003 §9).
/// </summary>
public sealed record BreakerState(
    bool IsOpen,

    DateTimeOffset? OpenedAt,

    DateTimeOffset? NextHealthCheckAt
);
