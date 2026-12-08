namespace PosApi;

/// <summary>
/// The POS's number for an order: the body of a 201, and of a 409 for an order it already has.
/// </summary>
public sealed record PosOrderCreatedDto(
    int PosOrderId
);