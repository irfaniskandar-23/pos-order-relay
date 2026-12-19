namespace GrabSimulator;

/// <summary>
/// One webhook the simulator sent, and what the POS should hold for its order afterwards.
/// </summary>
public sealed record SentOrder(
    string OrderId,

    string StoreId,

    string Scenario,

    bool ShouldReachPos,

    IReadOnlyList<PosLine> Lines,

    DateTimeOffset SentAt
);
