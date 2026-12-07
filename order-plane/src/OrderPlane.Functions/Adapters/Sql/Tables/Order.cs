using OrderPlane.Functions.Core.Rules;

namespace OrderPlane.Functions.Adapters.Sql.Tables;

/// <summary>
/// One order from a delivery platform, holding its current state.
/// </summary>
public sealed class Order
{
    public long Id { get; set; }

    public string Platform { get; set; } = "";

    public string PlatformOrderId { get; set; } = "";

    public string? PlatformShortOrderNumber { get; set; }

    public string PlatformStoreId { get; set; } = "";

    public int? PosCustomerId { get; set; }

    public Guid? PosStoreId { get; set; }

    public int? PosOrderId { get; set; }

    public OrderStatus Status { get; set; }

    public string? ReasonCode { get; set; }

    public DateTimeOffset StatusChangedAt { get; set; }

    public short AttemptCount { get; set; }

    public DateTimeOffset? NextTryAt { get; set; }

    public DateTimeOffset? LeaseExpiresAt { get; set; }

    public short RerunCount { get; set; }

    public short? SyncedVersion { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
