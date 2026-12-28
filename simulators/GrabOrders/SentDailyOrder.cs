namespace GrabOrders;

/// <summary>
/// One daily order and how it should end, as the simulator records it and the check reads it.
/// </summary>
public sealed record SentDailyOrder(
    string OrderId,

    string Scenario,

    string ExpectedStatus,

    int? ExpectedVersion
);
