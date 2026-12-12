using OpsPortal.Api.Models;

namespace OpsPortal.Api.Services;

public interface ISystemStatusService
{
    Task<SystemStatusDto> GetAsync(CancellationToken cancellationToken);
}
