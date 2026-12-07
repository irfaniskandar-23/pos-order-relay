namespace OrderPlane.Functions.Core.Outbox;

/// <summary>
/// Why an order message was sent (ADR-0003 §4).
/// </summary>
public enum ProcessingType
{
    NewOrder,
    Edit,
    Retry,
    Rerun,
    SetupRelease,
    Requeue,
    HealthCheck,
}
