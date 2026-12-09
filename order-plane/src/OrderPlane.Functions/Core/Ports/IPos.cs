using OrderPlane.Functions.Core.Processing;

namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// The POS, called once per run with no retry of its own (ADR-0003 §7).
/// </summary>
public interface IPos
{
    Task<PosAnswer> CreateAsync(StandardOrder order, Guid posStoreId, string posKey, string idempotencyKey, CancellationToken cancellationToken);

    /// <summary>
    /// Finds the POS order made for our external order ID, after a 409 (ADR-0003 §6).
    /// </summary>
    Task<PosAnswer> FindAsync(string externalOrderId, string posKey, CancellationToken cancellationToken);

    Task<PosAnswer> UpdateAsync(StandardOrder order, Guid posStoreId, int posOrderId, string posKey, string idempotencyKey, CancellationToken cancellationToken);
}
