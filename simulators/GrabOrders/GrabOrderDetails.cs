namespace GrabOrders;

/// <summary>
/// What varies between Grab orders: the customer, the time and the items (ADR-0021, stand-ins).
/// </summary>
public sealed record GrabOrderDetails(
    string OrderId,

    string StoreId,

    string ShortOrderNumber,

    DateTimeOffset OrderTime,

    string ReceiverName,

    string ReceiverPhone,

    bool IsEdit,

    IReadOnlyList<SampleItem> Items
);
