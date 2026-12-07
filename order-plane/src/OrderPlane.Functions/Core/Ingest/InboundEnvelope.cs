namespace OrderPlane.Functions.Core.Ingest;

/// <summary>
/// The only fields the webhook reads from an order; the rest stays raw (ADR-0003 §2).
/// </summary>
public sealed record InboundEnvelope(
    string PlatformOrderId,

    string PlatformStoreId,

    string? PlatformShortOrderNumber,

    bool IsEdit
);
