using OrderPlane.Functions.Core.Outbox;

namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// The transactional outbox (ADR-0003 §5): a row written with the change that needs it.
/// </summary>
public interface IOutboxRepository
{
    Task AddAsync(long orderId, OrderMessage message, CancellationToken cancellationToken);
}
