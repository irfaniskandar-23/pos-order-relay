using GrabOrders;

namespace GrabSimulator;

/// <summary>
/// One daily order: its webhooks in the order Grab sends them, and how it should end.
/// </summary>
public sealed record DailyOrder(
    IReadOnlyList<PlannedOrder> Webhooks,

    SentDailyOrder Expected
);
