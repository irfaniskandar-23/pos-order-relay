namespace OrderPlane.Functions.Core.Recovery;

/// <summary>
/// One platform store's day: orders received, and those that didn't reach the POS (M2 design).
/// </summary>
public sealed record StoreFailureRate(
    string Platform,

    string PlatformStoreId,

    int Received,

    int Failed
);
