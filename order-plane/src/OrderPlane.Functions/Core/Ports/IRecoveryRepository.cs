using OrderPlane.Functions.Core.Recovery;

namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// The SQL that brings parked orders back (ADR-0003 §9). It never commits: the unit of work does.
/// </summary>
public interface IRecoveryRepository
{
    /// <summary>
    /// Releases the POS store's <c>REQUIRE_SETUP</c> orders, by saved store or by linked platform store.
    /// </summary>
    Task<IReadOnlyList<ReleasedOrder>> ReleaseParkedAsync(Guid posStoreId, DateTimeOffset now, CancellationToken cancellationToken);
}
