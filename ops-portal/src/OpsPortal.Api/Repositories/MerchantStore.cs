namespace OpsPortal.Api.Repositories;

/// <summary>One row of <c>ops.Stores</c>: a POS store with its merchant.</summary>
public sealed class MerchantStore
{
    public int PosCustomerId { get; set; }

    public string MerchantName { get; set; } = "";

    public Guid PosStoreId { get; set; }

    public string StoreName { get; set; } = "";
}
