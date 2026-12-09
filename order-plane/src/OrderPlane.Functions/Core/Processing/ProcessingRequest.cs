using OrderPlane.Functions.Core.Outbox;

namespace OrderPlane.Functions.Core.Processing;

/// <summary>
/// Which order a queue message asks the processor to work on, and why it was sent (ADR-0003 §4, §6).
/// </summary>
public sealed record ProcessingRequest(
    string Platform,

    string PlatformOrderId,

    string? PlatformShortOrderNumber,

    ProcessingType ProcessingType
);
