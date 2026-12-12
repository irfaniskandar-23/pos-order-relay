using OpsPortal.Api.Models;
using OpsPortal.Api.Repositories;

namespace OpsPortal.Api.Services;

/// <summary>Groups each merchant's stores for the pickers, merchants by number and stores by name.</summary>
public sealed class MerchantsService(IRelayRepository repository) : IMerchantsService
{
    public async Task<MerchantsDto> GetAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<MerchantStore> stores = await repository.GetStoresAsync(cancellationToken);
        IReadOnlyList<StoreWaitingForSetup> waiting = await repository.GetStoresWaitingForSetupAsync(cancellationToken);

        var merchants = stores
            .GroupBy(store => store.PosCustomerId)
            .Select(ToMerchant)
            .OrderBy(merchant => merchant.MerchantId)
            .ToList();

        var storesWaitingForSetup = waiting
            .Select(ToStoreWaitingForSetup)
            .OrderBy(store => store.Platform)
            .ThenBy(store => store.PlatformStoreId)
            .ToList();

        return new MerchantsDto(merchants, storesWaitingForSetup);
    }

    private static MerchantDto ToMerchant(IGrouping<int, MerchantStore> merchantStores)
    {
        string merchantName = merchantStores.First().MerchantName;

        var stores = merchantStores
            .Select(ToStore)
            .OrderBy(store => store.Name)
            .ToList();

        return new MerchantDto(merchantStores.Key, merchantName, stores);
    }

    private static StoreDto ToStore(MerchantStore store)
    {
        return new StoreDto(store.PosStoreId, store.StoreName);
    }

    private static StoreWaitingForSetupDto ToStoreWaitingForSetup(StoreWaitingForSetup store)
    {
        return new StoreWaitingForSetupDto(store.Platform, store.PlatformStoreId);
    }
}
