namespace OpsPortal.Api.Repositories;

/// <summary>Everything the page reads from the relay database, one method per question.</summary>
public interface IRelayRepository
{
    Task<SystemStatus> GetSystemStatusAsync(CancellationToken cancellationToken);
}
