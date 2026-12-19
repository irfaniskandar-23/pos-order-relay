using GrabOrders;

namespace GrabSimulator;

/// <summary>
/// An order ready to send: its details, the Grab body built from them, and the POS lines it should become.
/// </summary>
public sealed record PlannedOrder(
    GrabOrderDetails Details,

    string Body
)
{
    public IReadOnlyList<PosLine> Lines()
    {
        return Details.Items
            .Select(ToLine)
            .ToList();
    }

    /// <summary>
    /// The order plane makes one POS line per Grab item, with the same code and quantity (M1.10 design).
    /// </summary>
    private static PosLine ToLine(SampleItem item)
    {
        return new PosLine(item.Code, item.Quantity);
    }
}
