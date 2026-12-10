using OrderPlane.Functions.Core.Processing;

namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// The POS stores' breakers, changed by guarded updates; a row is created on the store's first "POS down" (data model).
/// </summary>
public interface IBreakerRepository
{
    /// <summary>
    /// Empty when the store has no breaker row, which counts as closed.
    /// </summary>
    Task<BreakerState?> FindAsync(Guid posStoreId, CancellationToken cancellationToken);

    /// <summary>
    /// Counts a "POS down" result, creating the row if needed; <c>true</c> only for the call that opened the breaker.
    /// </summary>
    Task<bool> RecordDownAsync(Guid posStoreId, short threshold, DateTimeOffset now, DateTimeOffset nextHealthCheckAt, CancellationToken cancellationToken);

    /// <summary>
    /// A success: the count goes to 0, and an open breaker closes.
    /// </summary>
    Task RecordUpAsync(Guid posStoreId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Closes the breaker, unless another health check already moved it on.
    /// </summary>
    Task<bool> CloseAsync(Guid posStoreId, DateTimeOffset seenNextHealthCheckAt, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Moves the next health check, unless another health check already moved it on.
    /// </summary>
    Task<bool> RescheduleHealthCheckAsync(Guid posStoreId, DateTimeOffset seenNextHealthCheckAt, DateTimeOffset next, DateTimeOffset now, CancellationToken cancellationToken);
}
