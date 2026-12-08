namespace GrabOrders;

/// <summary>
/// One item of a sample order. The code is the merchant's own, as Grab sends it.
/// </summary>
public sealed record SampleItem(
    string Code,

    int Quantity,

    int Price,

    string Note,

    bool HasAddOn
);
