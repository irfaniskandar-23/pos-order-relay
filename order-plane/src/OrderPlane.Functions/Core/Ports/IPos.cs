using OrderPlane.Functions.Core.Processing;

namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// The POS, called once per run with no retry of its own (ADR-0003 §7).
/// </summary>
public interface IPos
{
    Task<PosAnswer> CreateAsync(StandardOrder order, Guid posStoreId, string posKey, string idempotencyKey, CancellationToken cancellationToken);
}
