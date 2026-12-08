namespace PosApi;

/// <summary>
/// An order the POS holds, as a look-up returns it.
/// </summary>
public sealed record PosOrderDto(
    int PosOrderId,

    string ExternalOrderId,

    string StoreId,

    IReadOnlyList<PosOrderLineDto> Lines
);