using OrderPlane.Functions.Core.Ingest;

namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// An order and its versions (ADR-0026 §1). Duplicates are decided by unique keys, never by a lookup (ADR-0003 §3).
/// </summary>
public interface IOrderRepository
{
    /// <summary>
    /// Stores a new order as received, with the payload as version 1. Throws <see cref="OrderAlreadyStoredException"/>.
    /// </summary>
    Task<long> AddOrderAsync(string platform, InboundEnvelope envelope, string rawPayload, CancellationToken cancellationToken);

    /// <summary>
    /// Moves an existing order back to received for an edit (ADR-0003 §8). Returns <c>null</c> when there's none.
    /// </summary>
    Task<long?> RestartForEditAsync(string platform, string platformOrderId, CancellationToken cancellationToken);

    /// <summary>
    /// Stores the next version as an edit. Throws <see cref="PayloadAlreadyStoredException"/>.
    /// </summary>
    Task AddEditVersionAsync(long orderId, string rawPayload, CancellationToken cancellationToken);
}
