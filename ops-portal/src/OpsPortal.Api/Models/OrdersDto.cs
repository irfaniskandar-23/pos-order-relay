namespace OpsPortal.Api.Models;

/// <summary>The cards and one page of the table (API contract, <c>GET /api/orders</c>).</summary>
public sealed record OrdersDto(
    DateTimeOffset CountedAt,

    string TimeZone,

    OrderFiltersDto Filters,

    OrderCardsDto Cards,

    PageDto<OrderRowDto> Orders,

    DateOnly? LatestDayWithOrders
);

/// <summary>The filters as the service read them, with UTC edges and names to show.</summary>
public sealed record OrderFiltersDto(
    DateTimeOffset From,

    DateTimeOffset To,

    MerchantFilterDto? Merchant,

    StoreFilterDto? Store,

    string? Platform,

    string? PlatformStoreId,

    IReadOnlyList<string> Status,

    IReadOnlyList<string> Cause,

    string? OrderId
);

public sealed record MerchantFilterDto(
    int MerchantId,

    string? Name
);

public sealed record StoreFilterDto(
    Guid StoreId,

    string? Name
);

/// <summary>Counted over the period and store only, never the status or cause.</summary>
public sealed record OrderCardsDto(
    int Received,

    int InPos,

    int NeedsAttention,

    int Stuck,

    int Retrying,

    int Processing,

    IReadOnlyList<StoreNeedingAttentionDto> StoresNeedingAttention
);

public sealed record StoreNeedingAttentionDto(
    Guid StoreId,

    string Name,

    int Count
);

public sealed record OrderRowDto(
    string Platform,

    string PlatformOrderId,

    string? ShortNumber,

    string? MerchantName,

    string? StoreName,

    string PlatformStoreId,

    DateTimeOffset ReceivedAt,

    string Status,

    bool IsStuck,

    string? ReasonCode,

    string? ReasonTitle
);
