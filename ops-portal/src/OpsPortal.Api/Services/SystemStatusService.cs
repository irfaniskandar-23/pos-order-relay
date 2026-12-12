using Microsoft.Extensions.Options;
using OpsPortal.Api.Models;
using OpsPortal.Api.Repositories;

namespace OpsPortal.Api.Services;

public sealed class SystemStatusService(
    IRelayRepository repository,
    TimeProvider timeProvider,
    IOptions<PortalSettings> settings) : ISystemStatusService
{
    public async Task<SystemStatusDto> GetAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset countedAt = timeProvider.GetUtcNow();
        SystemStatus status = await repository.GetSystemStatusAsync(cancellationToken);

        return new SystemStatusDto(
            countedAt,
            settings.Value.TimeZone,
            status.LastOrderReceivedAt,
            status.LastOrderProcessedAt,
            status.StoresWithPosDown);
    }
}
