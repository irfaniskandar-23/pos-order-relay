namespace OrderPlane.Functions.Adapters.Sql.Tables;

/// <summary>
/// One POS store's circuit breaker (ADR-0003 §9).
/// </summary>
public sealed class PosStoreBreaker
{
    public int Id { get; set; }

    public Guid PosStoreId { get; set; }

    public bool IsOpen { get; set; }

    public short ConsecutiveFailureCount { get; set; }

    public DateTimeOffset? OpenedAt { get; set; }

    public DateTimeOffset? NextHealthCheckAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
