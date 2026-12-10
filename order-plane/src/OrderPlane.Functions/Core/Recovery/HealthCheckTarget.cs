namespace OrderPlane.Functions.Core.Recovery;

/// <summary>
/// The order a health check looks up, and the POS store and customer its last run saved (M2 design).
/// </summary>
public sealed record HealthCheckTarget(
    long OrderId,

    string RawPayload,

    Guid PosStoreId,

    int PosCustomerId
);
