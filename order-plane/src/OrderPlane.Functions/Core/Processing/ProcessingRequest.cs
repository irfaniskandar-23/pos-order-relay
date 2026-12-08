namespace OrderPlane.Functions.Core.Processing;

/// <summary>
/// Which order a queue message asks the processor to work on (ADR-0003 §6).
/// </summary>
public sealed record ProcessingRequest(
    string Platform,

    string PlatformOrderId
);
