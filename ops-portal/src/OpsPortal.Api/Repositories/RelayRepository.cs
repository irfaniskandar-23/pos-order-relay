using Microsoft.EntityFrameworkCore;

namespace OpsPortal.Api.Repositories;

public sealed class RelayRepository(RelayDbContext context) : IRelayRepository
{
    public async Task<SystemStatus> GetSystemStatusAsync(CancellationToken cancellationToken)
    {
        SystemStatus status = await context.SystemStatus.SingleAsync(cancellationToken);
        return status;
    }
}
