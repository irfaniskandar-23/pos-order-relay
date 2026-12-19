namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// The warm-up's only question to the relay database (ADR-0008).
/// </summary>
public interface IReadyRepository
{
    /// <summary>
    /// Opens a connection, which wakes a paused free database.
    /// </summary>
    Task<bool> IsDatabaseAnsweringAsync(CancellationToken cancellationToken);
}
