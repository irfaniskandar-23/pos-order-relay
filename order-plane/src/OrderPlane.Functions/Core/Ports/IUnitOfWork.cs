namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// The service's transaction (ADR-0026 §1–2). A dropped connection replays the whole work.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Commits everything the work stored, or nothing. The work may run more than once.
    /// </summary>
    Task RunInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken);
}
