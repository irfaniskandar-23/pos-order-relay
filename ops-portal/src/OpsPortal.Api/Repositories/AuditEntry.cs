namespace OpsPortal.Api.Repositories;

/// <summary>One order in one confirmed re-run: who, what and how it ended (data model, <c>dbo.AuditEntries</c>).</summary>
public sealed class AuditEntry
{
    public long Id { get; set; }

    public Guid BatchId { get; set; }

    public string UserId { get; set; } = "";

    public string UserRole { get; set; } = "";

    public string ActionType { get; set; } = "";

    public string Platform { get; set; } = "";

    public string PlatformOrderId { get; set; } = "";

    public string Outcome { get; set; } = "";

    public string? OutcomeReason { get; set; }

    public short? RerunNumber { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
