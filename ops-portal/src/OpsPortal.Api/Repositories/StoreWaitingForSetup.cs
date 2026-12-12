namespace OpsPortal.Api.Repositories;

/// <summary>One row of <c>ops.StoresWaitingForSetup</c>: a platform store with orders parked for setup.</summary>
public sealed class StoreWaitingForSetup
{
    public string Platform { get; set; } = "";

    public string PlatformStoreId { get; set; } = "";
}
