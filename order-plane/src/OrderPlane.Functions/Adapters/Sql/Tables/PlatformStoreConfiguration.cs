using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OrderPlane.Functions.Adapters.Sql.Tables;

/// <summary>
/// <c>dbo.PlatformStores</c>, as in the data model.
/// </summary>
public sealed class PlatformStoreConfiguration : IEntityTypeConfiguration<PlatformStore>
{
    private const string Table = "PlatformStores";

    public void Configure(EntityTypeBuilder<PlatformStore> row)
    {
        row.ToTable(Table, AddChecks);
        row.HasKey(store => store.Id).HasName("PK_PlatformStores");
        row.HasAlternateKey(store => new { store.Platform, store.PlatformStoreId }).HasName("UQ_PlatformStores_Platform_PlatformStoreId");

        row.Property(store => store.Platform).HasColumnType("varchar(20)");
        row.Property(store => store.PlatformStoreId).HasColumnType("varchar(64)");
        row.Property(store => store.CreatedAt).HasColumnType(TimeColumns.Type).HasDefaultValueSql(TimeColumns.Now, "DF_PlatformStores_CreatedAt");
        row.Property(store => store.UpdatedAt).HasColumnType(TimeColumns.Type).HasDefaultValueSql(TimeColumns.Now, "DF_PlatformStores_UpdatedAt");

        row.HasOne<PosStore>()
            .WithMany()
            .HasForeignKey(store => store.PosStoreId)
            .HasPrincipalKey(posStore => posStore.PosStoreId)
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_PlatformStores_PosStores_PosStoreId");

        row.HasIndex(store => store.PosStoreId).HasDatabaseName("IX_PlatformStores_PosStoreId");
    }

    private static void AddChecks(TableBuilder<PlatformStore> table)
    {
        table.HasUtcCheck(Table, "CreatedAt");
        table.HasUtcCheck(Table, "UpdatedAt");
    }
}
