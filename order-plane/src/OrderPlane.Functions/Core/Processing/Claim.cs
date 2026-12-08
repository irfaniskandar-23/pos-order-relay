namespace OrderPlane.Functions.Core.Processing;

/// <summary>
/// The claim's outcome: the order, or why this run can't work on it.
/// </summary>
public sealed record Claim(
    ClaimedOrder? Order,

    ClaimState State
);

public enum ClaimState
{
    Claimed,
    NotDue,
    LeaseHeld,
    NotFound,
}
