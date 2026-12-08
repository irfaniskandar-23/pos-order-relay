namespace OrderPlane.Functions.Core.Processing;

/// <summary>
/// The POS store a platform store is set up for, and the POS customer that owns it (ADR-0022 §2).
/// </summary>
public sealed record PosStoreRef(
    Guid PosStoreId,

    int PosCustomerId
);
