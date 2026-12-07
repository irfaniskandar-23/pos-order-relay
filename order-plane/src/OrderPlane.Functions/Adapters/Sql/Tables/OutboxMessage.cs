using OrderPlane.Functions.Core.Outbox;

namespace OrderPlane.Functions.Adapters.Sql.Tables;

/// <summary>
/// One message to send to the orders queue: the transactional outbox (ADR-0003 §5).
/// </summary>
public sealed class OutboxMessage
{
    public long Id { get; set; }

    public long OrderId { get; set; }

    public ProcessingType ProcessingType { get; set; }

    public string Body { get; set; } = "";

    public DateTimeOffset ScheduledAt { get; set; }

    public string? TraceParent { get; set; }

    public DateTimeOffset? SubmittedAt { get; set; }

    public short SendFailureCount { get; set; }

    public string? LastSendError { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
