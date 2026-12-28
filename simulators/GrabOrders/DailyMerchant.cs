namespace GrabOrders;

public sealed record DailyMerchant(
    int PosCustomerId,

    string Name,

    IReadOnlyList<DemoStore> Stores
);
