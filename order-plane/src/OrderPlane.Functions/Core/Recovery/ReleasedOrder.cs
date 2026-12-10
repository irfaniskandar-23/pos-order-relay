namespace OrderPlane.Functions.Core.Recovery;

/// <summary>
/// A parked order set back to <c>QUEUED</c>, with what its <c>SETUP_RELEASE</c> message needs (ADR-0003 §9).
/// </summary>
public sealed record ReleasedOrder(
    long OrderId,

    string Platform,

    string PlatformOrderId,

    string? PlatformShortOrderNumber
);
