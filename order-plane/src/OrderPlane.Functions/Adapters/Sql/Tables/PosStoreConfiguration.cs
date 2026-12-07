using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OrderPlane.Functions.Adapters.Sql.Tables;

/// <summary>
/// <c>dbo.PosStores</c>, as in the data model.
/// </summary>
public sealed class PosStoreConfiguration : IEntityTypeConfiguration<PosStore>
{
    private const string Table = "PosStores";

    public void Configure(EntityTypeBuilder<PosStore> row)
    {
        row.ToTable(Table, AddChecks);
        row.HasKey(store => store.Id).HasName("PK_PosStores");
        row.HasAlternateKey(store => store.PosStoreId).HasName("UQ_PosStores_PosStoreId");

        row.Property(store => store.Name).HasColumnType("nvarchar(200)");
        row.Property(store => store.CreatedAt).HasColumnType(TimeColumns.Type).HasDefaultValueSql(TimeColumns.Now, "DF_PosStores_CreatedAt");
        row.Property(store => store.UpdatedAt).HasColumnType(TimeColumns.Type).HasDefaultValueSql(TimeColumns.Now, "DF_PosStores_UpdatedAt");

        row.HasOne<PosCustomer>()
            .WithMany()
            .HasForeignKey(store => store.PosCustomerId)
            .HasPrincipalKey(customer => customer.PosCustomerId)
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_PosStores_PosCustomers_PosCustomerId");

        row.HasIndex(store => store.PosCustomerId).HasDatabaseName("IX_PosStores_PosCustomerId");
    }

    private static void AddChecks(TableBuilder<PosStore> table)
    {
        table.HasUtcCheck(Table, "CreatedAt");
        table.HasUtcCheck(Table, "UpdatedAt");
    }
}
