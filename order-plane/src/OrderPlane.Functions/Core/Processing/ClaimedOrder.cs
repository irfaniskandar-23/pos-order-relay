namespace OrderPlane.Functions.Core.Processing;

/// <summary>
/// An order this run holds the lease on, with its latest version and POS number once synced (ADR-0003 §6).
/// </summary>
public sealed record ClaimedOrder(
    long OrderId,

    short Version,

    string RawPayload,

    string PlatformStoreId,

    short AttemptCount,

    short RerunCount,

    DateTimeOffset LeaseExpiresAt,

    int? PosOrderId
);
