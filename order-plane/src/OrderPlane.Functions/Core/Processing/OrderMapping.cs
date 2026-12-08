namespace OrderPlane.Functions.Core.Processing;

/// <summary>
/// Either the standard order, or why it can't be mapped exactly; a refusal makes the order REJECTED (ADR-0003 §6).
/// </summary>
public sealed record OrderMapping(
    StandardOrder? Order,

    string? Problem
)
{
    public static OrderMapping Mapped(StandardOrder order)
    {
        return new OrderMapping(order, null);
    }

    public static OrderMapping Refused(string problem)
    {
        return new OrderMapping(null, problem);
    }
}
