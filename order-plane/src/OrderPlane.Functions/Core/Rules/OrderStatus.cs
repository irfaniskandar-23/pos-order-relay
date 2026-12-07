namespace OrderPlane.Functions.Core.Rules;

/// <summary>
/// The seven order statuses (ADR-0003 §8). Stuck is never stored.
/// </summary>
public enum OrderStatus
{
    Received,
    Queued,
    RetryScheduled,
    Completed,
    Rejected,
    RequireSetup,
    Failed,
}
