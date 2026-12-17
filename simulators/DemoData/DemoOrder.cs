using GrabOrders;

namespace DemoData;

/// <summary>
/// One order of the demo day, before it's written as rows.
/// </summary>
public sealed record DemoOrder(
    DemoStore Store,

    string PlatformOrderId,

    string ShortOrderNumber,

    DateTimeOffset ReceivedAt,

    DemoOutcome Outcome,

    bool IsEdited,

    IReadOnlyList<SampleItem> Items,

    string ReceiverName,

    string ReceiverPhone,

    int PosOrderId
);
