namespace GrabOrders;

/// <summary>
/// One demo store; a store with no POS store is one nobody has set up yet.
/// </summary>
public sealed record DemoStore(
    string PlatformStoreId,

    int? PosCustomerId,

    string? MerchantName,

    Guid? PosStoreId,

    string? Name,

    IReadOnlyList<DemoMenuItem> Menu
);
