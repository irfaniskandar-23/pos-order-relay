namespace OrderPlane.Functions.Core.Processing;

/// <summary>
/// What the function does with the queue message once the run is over (M1.11a design).
/// </summary>
public enum Settlement
{
    Complete,
    LeaveForLock,
}
