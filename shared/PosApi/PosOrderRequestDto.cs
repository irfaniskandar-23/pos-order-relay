namespace PosApi;

/// <summary>
/// An order as the POS takes it, for a create or an update (M1.9 design).
/// </summary>
public sealed record PosOrderRequestDto(
    string ExternalOrderId,

    string StoreId,

    IReadOnlyList<PosOrderLineDto> Lines
);