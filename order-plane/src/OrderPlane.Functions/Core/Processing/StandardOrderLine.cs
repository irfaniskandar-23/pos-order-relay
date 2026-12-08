namespace OrderPlane.Functions.Core.Processing;

/// <summary>
/// One ordered item; the price is for one item, in sen (M1.10 design).
/// </summary>
public sealed record StandardOrderLine(
    string ItemCode,

    int Quantity,

    int UnitPrice,

    string? Note
);
