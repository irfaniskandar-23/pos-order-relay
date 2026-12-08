namespace OrderPlane.Functions.Core.Processing;

/// <summary>
/// One platform's order in the order plane's own shape, ready for the POS (ADR-0007).
/// </summary>
public sealed record StandardOrder(
    string ExternalOrderId,

    IReadOnlyList<StandardOrderLine> Lines
);
