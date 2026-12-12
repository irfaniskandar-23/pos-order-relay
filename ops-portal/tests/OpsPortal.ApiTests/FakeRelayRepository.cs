using OpsPortal.Api.Repositories;

namespace OpsPortal.ApiTests;

/// <summary>Answers from memory, so API tests need no database (ADR-0027 §7).</summary>
internal sealed class FakeRelayRepository : IRelayRepository
{
    public SystemStatus Status { get; init; } = new();

    public IReadOnlyList<MerchantStore> Stores { get; init; } = [];

    public IReadOnlyList<StoreWaitingForSetup> StoresWaitingForSetup { get; init; } = [];

    public Task<SystemStatus> GetSystemStatusAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(Status);
    }

    public Task<IReadOnlyList<MerchantStore>> GetStoresAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(Stores);
    }

    public Task<IReadOnlyList<StoreWaitingForSetup>> GetStoresWaitingForSetupAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(StoresWaitingForSetup);
    }
}
