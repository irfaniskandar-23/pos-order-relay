namespace OrderPlane.Functions.Core.Outbox;

/// <summary>
/// A queue message: the order's identifiers and why it was sent, never its contents (ADR-0003 §4).
/// </summary>
public sealed record OrderMessage(
    string Platform,

    string PlatformOrderId,

    string? PlatformShortOrderNumber,

    ProcessingType ProcessingType
);
