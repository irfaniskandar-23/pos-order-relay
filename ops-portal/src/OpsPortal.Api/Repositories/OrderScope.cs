namespace OpsPortal.Api.Repositories;

/// <summary>The orders the cards count: a period and a store, with edges in UTC (<c>From</c> inclusive, <c>To</c> exclusive).</summary>
public sealed record OrderScope(
    DateTimeOffset Now,

    TimeSpan QueuedStuckMargin,

    TimeSpan RetryStuckMargin,

    DateTimeOffset From,

    DateTimeOffset To,

    int? PosCustomerId,

    bool MerchantNotSetUp,

    Guid? PosStoreId,

    string? Platform,

    string? PlatformStoreId
);
