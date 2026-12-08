namespace PosApi;

/// <summary>
/// One line of a POS order. The price is in sen, as Grab sends it; the note is the customer's.
/// </summary>
public sealed record PosOrderLineDto(
    string ItemCode,

    int Quantity,

    int UnitPrice,

    string? Note
);
