using OrderPlane.Functions.Core.Processing;

namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// The processor's SQL: the lease, the store lookup and the one result write (ADR-0003 §6).
/// </summary>
public interface IProcessingRepository
{
    Task<Claim> ClaimAsync(ProcessingRequest request, DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken cancellationToken);

    Task<PosStoreRef?> FindStoreAsync(string platform, string platformStoreId, CancellationToken cancellationToken);

    /// <summary>
    /// Returns <c>false</c>, writing nothing, when the lease is no longer this run's.
    /// </summary>
    Task<bool> WriteResultAsync(ResultWrite write, DateTimeOffset now, CancellationToken cancellationToken);
}
