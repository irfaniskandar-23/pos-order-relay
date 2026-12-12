namespace OpsPortal.Api.Models;

/// <summary>What the merchant and store pickers need (API contract, <c>GET /api/merchants</c>).</summary>
public sealed record MerchantsDto(
    IReadOnlyList<MerchantDto> Merchants,

    IReadOnlyList<StoreWaitingForSetupDto> StoresWaitingForSetup
);

public sealed record MerchantDto(
    int MerchantId,

    string Name,

    IReadOnlyList<StoreDto> Stores
);

public sealed record StoreDto(
    Guid StoreId,

    string Name
);

public sealed record StoreWaitingForSetupDto(
    string Platform,

    string PlatformStoreId
);
