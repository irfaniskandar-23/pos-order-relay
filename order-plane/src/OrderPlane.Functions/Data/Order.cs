using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OrderPlane.Functions.Data;

// One order from a delivery platform, holding its current state (data-model.md, dbo.Orders). It's the only
// order table whose rows change: an edit updates this row and adds an OrderVersions row.
public sealed class Order
{
    // Internal only. Outside the database an order is Platform plus PlatformOrderId.
    public long Id { get; set; }

    public required string Platform { get; set; }

    // Grab's orderID, the duplicate guard.
    public required string PlatformOrderId { get; set; }

    // Grab's shortOrderNumber (GF-123), shown on the tablet. Never unique.
    public string? PlatformShortOrderNumber { get; set; }

    // Grab's merchantID. No foreign key: an order can arrive before its store is set up.
    public required string PlatformStoreId { get; set; }

    // Who the order was processed for, saved once the processor finds the store. Set together.
    public int? PosCustomerId { get; set; }

    public Guid? PosStoreId { get; set; }

    // The POS's order number. Set once: an edit updates the same POS order.
    public int? PosOrderId { get; set; }

    // No default: the webhook writes RECEIVED itself.
    public OrderStatus Status { get; set; }

    // Why the order is in its status, as an error-catalog code. Set exactly when the status needs one.
    public string? ReasonCode { get; set; }

    // Moves only when Status changes, so a crashing processor can't make a stuck order look fresh.
    public DateTimeOffset StatusChangedAt { get; set; }

    public short AttemptCount { get; set; }

    // When a RETRY_SCHEDULED order is due again. Set exactly when RETRY_SCHEDULED.
    public DateTimeOffset? NextTryAt { get; set; }

    // "Reserved until": only one processor works on an order at a time.
    public DateTimeOffset? LeaseExpiresAt { get; set; }

    // Part of the idempotency key. Never reset.
    public short RerunCount { get; set; }

    // Which version the POS has.
    public short? SyncedVersion { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class OrderTable : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> entity)
    {
        entity.ToTable("Orders");
        entity.HasKey(order => order.Id).HasName("PK_Orders");
        // The ID first, so support can search by it without choosing a platform.
        entity.HasAlternateKey(order => new { order.PlatformOrderId, order.Platform })
            .HasName("UQ_Orders_PlatformOrderId_Platform");

        entity.Property(order => order.Platform).HasColumnType("varchar(20)");
        entity.Property(order => order.PlatformOrderId).HasColumnType("varchar(64)");
        entity.Property(order => order.PlatformShortOrderNumber).HasColumnType("varchar(32)");
        entity.Property(order => order.PlatformStoreId).HasColumnType("varchar(64)");
        entity.Property(order => order.Status).HasColumnType("varchar(20)").HasConversion<CodeConverter<OrderStatus>>();
        entity.Property(order => order.ReasonCode).HasColumnType("varchar(50)");
        entity.UtcTime(order => order.StatusChangedAt).DefaultsToNow();
        entity.Property(order => order.AttemptCount).DefaultsTo((short)0);
        entity.UtcTime(order => order.NextTryAt);
        entity.UtcTime(order => order.LeaseExpiresAt);
        entity.Property(order => order.RerunCount).DefaultsTo((short)0);
        entity.UtcTime(order => order.CreatedAt).DefaultsToNow();

        entity.Check("Status", "Status IN ('RECEIVED','QUEUED','RETRY_SCHEDULED','COMPLETED','REJECTED','REQUIRE_SETUP','FAILED')");
        entity.Check("ReasonCode", """
               (Status IN ('RETRY_SCHEDULED','REJECTED','REQUIRE_SETUP','FAILED') AND ReasonCode IS NOT NULL)
            OR (Status IN ('RECEIVED','QUEUED','COMPLETED')                    AND ReasonCode IS NULL)
            """);
        entity.Check("NextTryAt", """
               (Status =  'RETRY_SCHEDULED' AND NextTryAt IS NOT NULL)
            OR (Status <> 'RETRY_SCHEDULED' AND NextTryAt IS NULL)
            """);
        entity.Check("Completed", "Status <> 'COMPLETED' OR (SyncedVersion IS NOT NULL AND PosOrderId IS NOT NULL)");
        entity.Check("PosStore", """
               (PosStoreId IS NULL     AND PosCustomerId IS NULL)
            OR (PosStoreId IS NOT NULL AND PosCustomerId IS NOT NULL)
            """);
        entity.Check("AttemptCount", "AttemptCount >= 0");
        entity.Check("RerunCount", "RerunCount >= 0");

        // Copied from setup rows that exist, so they have foreign keys. There's deliberately none on the pair:
        // a store moving to another customer must not be blocked by its past orders.
        entity.HasOne<PosCustomer>().WithMany()
            .HasForeignKey(order => order.PosCustomerId)
            .HasPrincipalKey(customer => customer.PosCustomerId)
            .HasConstraintName("FK_Orders_PosCustomers_PosCustomerId")
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasOne<PosStore>().WithMany()
            .HasForeignKey(order => order.PosStoreId)
            .HasPrincipalKey(store => store.PosStoreId)
            .HasConstraintName("FK_Orders_PosStores_PosStoreId")
            .OnDelete(DeleteBehavior.NoAction);

        // One POS order per Grab order; search by POS order number. Filtered, because a UNIQUE constraint
        // treats every empty PosOrderId as equal.
        entity.HasIndex(order => new { order.PosOrderId, order.PosCustomerId })
            .IsUnique()
            .HasFilter("PosOrderId IS NOT NULL")
            .HasDatabaseName("UQ_Orders_PosOrderId_PosCustomerId");
        // The portal's table, cards and filters for a time range; the daily check.
        entity.HasIndex(order => order.CreatedAt)
            .IncludeProperties(order => new
            {
                order.Status,
                order.ReasonCode,
                order.StatusChangedAt,
                order.NextTryAt,
                order.Platform,
                order.PlatformStoreId,
                order.PosCustomerId,
                order.PosStoreId,
            })
            .HasDatabaseName("IX_Orders_CreatedAt");
        // Stuck orders at any age, for the system strip and the daily check.
        entity.HasIndex(order => new { order.Status, order.StatusChangedAt })
            .IncludeProperties(order => order.NextTryAt)
            .HasFilter("Status IN ('RECEIVED','QUEUED','RETRY_SCHEDULED')")
            .HasDatabaseName("IX_Orders_InFlight");
        // Releasing parked orders (ADR-0003 §9).
        entity.HasIndex(order => new { order.Platform, order.PlatformStoreId })
            .IncludeProperties(order => new { order.PosCustomerId, order.PosStoreId })
            .HasFilter("Status = 'REQUIRE_SETUP'")
            .HasDatabaseName("IX_Orders_RequireSetup");
        // Support searching "GF-123" on a given day.
        entity.HasIndex(order => new { order.PlatformShortOrderNumber, order.CreatedAt })
            .HasDatabaseName("IX_Orders_PlatformShortOrderNumber");
    }
}
