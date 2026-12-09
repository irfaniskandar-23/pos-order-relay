namespace OrderPlane.Functions.Core.Processing;

/// <summary>
/// The claim's outcome: the order, or why this run can't work on it.
/// </summary>
public sealed record Claim(
    ClaimedOrder? Order,

    ClaimState State,

    HeldLease? Held
);

/// <summary>
/// Another run's lease, so this message can be rescheduled for after it (ADR-0003 §6, step 1).
/// </summary>
public sealed record HeldLease(
    long OrderId,

    DateTimeOffset ExpiresAt
);

public enum ClaimState
{
    Claimed,
    NotDue,
    LeaseHeld,
    NotFound,
}
