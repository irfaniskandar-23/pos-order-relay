using Microsoft.EntityFrameworkCore;

namespace OpsPortal.Api.Repositories;

public sealed class RelayRepository(RelayDbContext context) : IRelayRepository
{
    public async Task<SystemStatus> GetSystemStatusAsync(CancellationToken cancellationToken)
    {
        SystemStatus status = await context.SystemStatus.SingleAsync(cancellationToken);
        return status;
    }

    public async Task<IReadOnlyList<MerchantStore>> GetStoresAsync(CancellationToken cancellationToken)
    {
        List<MerchantStore> stores = await context.Stores.ToListAsync(cancellationToken);
        return stores;
    }

    public async Task<IReadOnlyList<StoreWaitingForSetup>> GetStoresWaitingForSetupAsync(CancellationToken cancellationToken)
    {
        List<StoreWaitingForSetup> stores = await context.StoresWaitingForSetup.ToListAsync(cancellationToken);
        return stores;
    }
}
