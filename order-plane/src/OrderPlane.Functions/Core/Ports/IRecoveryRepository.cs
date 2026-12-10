using OrderPlane.Functions.Core.Recovery;

namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// The recovery SQL: releasing parked orders and the daily check's counts (ADR-0003 §9). It never commits.
/// </summary>
public interface IRecoveryRepository
{
    /// <summary>
    /// Releases the POS store's <c>REQUIRE_SETUP</c> orders, by saved store or by linked platform store.
    /// </summary>
    Task<IReadOnlyList<ReleasedOrder>> ReleaseParkedAsync(Guid posStoreId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// The daily run's release: the oldest parked order of each platform store.
    /// </summary>
    Task<IReadOnlyList<ReleasedOrder>> ReleaseOnePerStoreAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Stuck orders of any age, by the data model's rule.
    /// </summary>
    Task<int> CountStuckAsync(DateTimeOffset now, TimeSpan queuedMargin, TimeSpan retryMargin, CancellationToken cancellationToken);

    /// <summary>
    /// Each platform store's orders received in the window, and those that didn't reach the POS.
    /// </summary>
    Task<IReadOnlyList<StoreFailureRate>> FailureRatesAsync(DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, TimeSpan queuedMargin, TimeSpan retryMargin, CancellationToken cancellationToken);
}
