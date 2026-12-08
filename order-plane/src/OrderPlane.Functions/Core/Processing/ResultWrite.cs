using OrderPlane.Functions.Core.Rules;

namespace OrderPlane.Functions.Core.Processing;

/// <summary>
/// One run's result: the <c>ProcessingResults</c> row and the order's new state, written together (ADR-0003 §6, step 7).
/// </summary>
public sealed record ResultWrite(
    long OrderId,

    short Version,

    DateTimeOffset Lease,

    OrderStatus Status,

    string? ReasonCode,

    PosCall Call,

    int? StatusCode,

    string? IdempotencyKey,

    int? DurationMs,

    short? AttemptNumber,

    string? ErrorDetail,

    string? TraceId,

    PosStoreRef? Store,

    int? PosOrderId,

    DateTimeOffset? NextTryAt
);
