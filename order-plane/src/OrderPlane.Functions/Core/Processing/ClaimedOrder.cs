namespace OrderPlane.Functions.Core.Processing;

/// <summary>
/// An order this run holds the lease on, with its latest version (ADR-0003 §6, step 1).
/// </summary>
public sealed record ClaimedOrder(
    long OrderId,

    short Version,

    string RawPayload,

    string PlatformStoreId,

    short AttemptCount,

    short RerunCount,

    DateTimeOffset LeaseExpiresAt
);
