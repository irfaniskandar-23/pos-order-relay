namespace OpsPortal.Api.Repositories;

/// <summary>How many orders a store has in one status, Stuck or not. The cards are sums of these.</summary>
public sealed record OrderCount(
    Guid? PosStoreId,

    string? StoreName,

    string Status,

    bool IsStuck,

    int Count
);
