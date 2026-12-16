namespace OpsPortal.Api.Repositories;

/// <summary>One row of <c>ops.OrderList</c>: an order, with its store looked up and Stuck worked out.</summary>
public sealed class OrderListRow
{
    public long OrderId { get; set; }

    public string Platform { get; set; } = "";

    public string PlatformOrderId { get; set; } = "";

    public string? PlatformShortOrderNumber { get; set; }

    public string PlatformStoreId { get; set; } = "";

    public int? PosOrderId { get; set; }

    public int? PosCustomerId { get; set; }

    public string? MerchantName { get; set; }

    public Guid? PosStoreId { get; set; }

    public string? StoreName { get; set; }

    public string Status { get; set; } = "";

    public string? ReasonCode { get; set; }

    public short AttemptCount { get; set; }

    public short RerunCount { get; set; }

    public short? SyncedVersion { get; set; }

    public DateTimeOffset? NextTryAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public bool IsStuck { get; set; }
}
