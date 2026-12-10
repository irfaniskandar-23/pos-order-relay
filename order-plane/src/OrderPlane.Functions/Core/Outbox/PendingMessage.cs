namespace OrderPlane.Functions.Core.Outbox;

/// <summary>
/// An outbox row still to send: its Id is the message's Id (data model: OutboxMessages).
/// </summary>
public sealed record PendingMessage(
    long Id,

    long OrderId,

    string Body,

    DateTimeOffset ScheduledAt,

    string? TraceParent
);
