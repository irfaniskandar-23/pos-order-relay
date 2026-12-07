using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderPlane.Functions.Core.Rules;

namespace OrderPlane.Functions.Adapters.Sql.Tables;

/// <summary>
/// <c>dbo.Orders</c>, as in the data model.
/// </summary>
public sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    private const string Table = "Orders";

    private const string StatusCheck = """
        Status IN
                ('RECEIVED','QUEUED','RETRY_SCHEDULED','COMPLETED','REJECTED','REQUIRE_SETUP','FAILED')
        """;

    private const string ReasonCodeCheck = """
               (Status IN ('RETRY_SCHEDULED','REJECTED','REQUIRE_SETUP','FAILED') AND ReasonCode IS NOT NULL)
            OR (Status IN ('RECEIVED','QUEUED','COMPLETED')                    AND ReasonCode IS NULL)
        """;

    private const string NextTryAtCheck = """
               (Status =  'RETRY_SCHEDULED' AND NextTryAt IS NOT NULL)
            OR (Status <> 'RETRY_SCHEDULED' AND NextTryAt IS NULL)
        """;

    private const string CompletedCheck = "Status <> 'COMPLETED' OR (SyncedVersion IS NOT NULL AND PosOrderId IS NOT NULL)";

    private const string PosStoreCheck = """
               (PosStoreId IS NULL     AND PosCustomerId IS NULL)
            OR (PosStoreId IS NOT NULL AND PosCustomerId IS NOT NULL)
        """;

    public void Configure(EntityTypeBuilder<Order> row)
    {
        row.ToTable(Table, AddChecks);
        row.HasKey(order => order.Id).HasName("PK_Orders");
        row.HasAlternateKey(order => new { order.PlatformOrderId, order.Platform }).HasName("UQ_Orders_PlatformOrderId_Platform");

        row.Property(order => order.Platform).HasColumnType("varchar(20)");
        row.Property(order => order.PlatformOrderId).HasColumnType("varchar(64)");
        row.Property(order => order.PlatformShortOrderNumber).HasColumnType("varchar(32)");
        row.Property(order => order.PlatformStoreId).HasColumnType("varchar(64)");
        row.Property(order => order.Status).HasConversion<CodeConverter<OrderStatus>>().HasColumnType("varchar(20)");
        row.Property(order => order.ReasonCode).HasColumnType("varchar(50)");
        row.Property(order => order.StatusChangedAt).HasColumnType(TimeColumns.Type).HasDefaultValueSql(TimeColumns.Now, "DF_Orders_StatusChangedAt");
        row.Property(order => order.AttemptCount).HasDefaultValue((short)0, "DF_Orders_AttemptCount");
        row.Property(order => order.NextTryAt).HasColumnType(TimeColumns.Type);
        row.Property(order => order.LeaseExpiresAt).HasColumnType(TimeColumns.Type);
        row.Property(order => order.RerunCount).HasDefaultValue((short)0, "DF_Orders_RerunCount");
        row.Property(order => order.CreatedAt).HasColumnType(TimeColumns.Type).HasDefaultValueSql(TimeColumns.Now, "DF_Orders_CreatedAt");

        row.HasOne<PosCustomer>()
            .WithMany()
            .HasForeignKey(order => order.PosCustomerId)
            .HasPrincipalKey(customer => customer.PosCustomerId)
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_Orders_PosCustomers_PosCustomerId");

        row.HasOne<PosStore>()
            .WithMany()
            .HasForeignKey(order => order.PosStoreId)
            .HasPrincipalKey(store => store.PosStoreId)
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_Orders_PosStores_PosStoreId");

        AddIndexes(row);
    }

    private static void AddIndexes(EntityTypeBuilder<Order> row)
    {
        row.HasIndex(order => new { order.PosOrderId, order.PosCustomerId })
            .IsUnique()
            .HasFilter("PosOrderId IS NOT NULL")
            .HasDatabaseName("UQ_Orders_PosOrderId_PosCustomerId");

        row.HasIndex(order => order.CreatedAt)
            .IncludeProperties(order => new { order.Status, order.ReasonCode, order.StatusChangedAt, order.NextTryAt, order.Platform, order.PlatformStoreId, order.PosCustomerId, order.PosStoreId })
            .HasDatabaseName("IX_Orders_CreatedAt");

        row.HasIndex(order => new { order.Status, order.StatusChangedAt })
            .IncludeProperties(order => order.NextTryAt)
            .HasFilter("Status IN ('RECEIVED','QUEUED','RETRY_SCHEDULED')")
            .HasDatabaseName("IX_Orders_InFlight");

        row.HasIndex(order => new { order.Platform, order.PlatformStoreId })
            .IncludeProperties(order => new { order.PosCustomerId, order.PosStoreId })
            .HasFilter("Status = 'REQUIRE_SETUP'")
            .HasDatabaseName("IX_Orders_RequireSetup");

        row.HasIndex(order => new { order.PlatformShortOrderNumber, order.CreatedAt })
            .HasDatabaseName("IX_Orders_PlatformShortOrderNumber");
    }

    private static void AddChecks(TableBuilder<Order> table)
    {
        table.HasCheckConstraint("CK_Orders_Status", StatusCheck);
        table.HasCheckConstraint("CK_Orders_ReasonCode", ReasonCodeCheck);
        table.HasCheckConstraint("CK_Orders_NextTryAt", NextTryAtCheck);
        table.HasCheckConstraint("CK_Orders_Completed", CompletedCheck);
        table.HasCheckConstraint("CK_Orders_PosStore", PosStoreCheck);
        table.HasCheckConstraint("CK_Orders_AttemptCount", "AttemptCount >= 0");
        table.HasCheckConstraint("CK_Orders_RerunCount", "RerunCount >= 0");
        table.HasUtcCheck(Table, "StatusChangedAt");
        table.HasUtcCheck(Table, "NextTryAt");
        table.HasUtcCheck(Table, "LeaseExpiresAt");
        table.HasUtcCheck(Table, "CreatedAt");
    }
}
