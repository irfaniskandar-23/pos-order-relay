using OrderPlane.Functions.Core.Outbox;

namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// The transactional outbox (ADR-0003 §5): a row written with the change that needs it.
/// </summary>
public interface IOutboxRepository
{
    Task AddAsync(long orderId, OrderMessage message, CancellationToken cancellationToken);

    /// <summary>
    /// The order's rows not yet accepted by the queue, oldest first.
    /// </summary>
    Task<IReadOnlyList<PendingMessage>> FindUnsentAsync(string platform, string platformOrderId, CancellationToken cancellationToken);

    /// <summary>
    /// Marks the row accepted by the queue, unless it already is.
    /// </summary>
    Task MarkSubmittedAsync(long outboxId, CancellationToken cancellationToken);

    /// <summary>
    /// Counts a failed send and keeps its error, which explains an order stuck in received.
    /// </summary>
    Task RecordSendFailureAsync(long outboxId, string error, CancellationToken cancellationToken);
}
