using OrderPlane.Functions.Core.Admin;

namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// The re-run's guarded update (ADR-0003 §9). It never commits.
/// </summary>
public interface IRerunRepository
{
    /// <summary>
    /// Sets a <c>FAILED</c> or <c>REJECTED</c> order back to <c>QUEUED</c>; null when the order is in any other state.
    /// </summary>
    Task<RerunOrder?> QueueForRerunAsync(RerunTarget target, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// The order's status, or null when no order has this ID.
    /// </summary>
    Task<string?> FindStatusAsync(RerunTarget target, CancellationToken cancellationToken);
}
