using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OrderPlane.Functions.Data;

// One POS store (data-model.md, dbo.PosStores). The owning customer lives here, not on each platform link.
public sealed class PosStore
{
    public int Id { get; set; }

    // The POS's store ID.
    public Guid PosStoreId { get; set; }

    public int PosCustomerId { get; set; }

    public required string Name { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class PosStoreTable : IEntityTypeConfiguration<PosStore>
{
    public void Configure(EntityTypeBuilder<PosStore> entity)
    {
        entity.ToTable("PosStores");
        entity.HasKey(store => store.Id).HasName("PK_PosStores");
        entity.HasAlternateKey(store => store.PosStoreId).HasName("UQ_PosStores_PosStoreId");

        entity.Property(store => store.Name).HasColumnType("nvarchar(200)");
        entity.RowTimestamps(store => store.CreatedAt, store => store.UpdatedAt);

        entity.HasOne<PosCustomer>().WithMany()
            .HasForeignKey(store => store.PosCustomerId)
            .HasPrincipalKey(customer => customer.PosCustomerId)
            .HasConstraintName("FK_PosStores_PosCustomers_PosCustomerId")
            .OnDelete(DeleteBehavior.NoAction);

        // A merchant's stores, for the portal's filter list; the foreign key.
        entity.HasIndex(store => store.PosCustomerId).HasDatabaseName("IX_PosStores_PosCustomerId");
    }
}
