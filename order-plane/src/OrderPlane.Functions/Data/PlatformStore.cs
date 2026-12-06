using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OrderPlane.Functions.Data;

// A store as one platform knows it, linked to its POS store (data-model.md, dbo.PlatformStores).
// The processor looks it up for every order.
public sealed class PlatformStore
{
    public int Id { get; set; }

    // A platform code from the adapter registry (ADR-0007), so there's no CHECK.
    public required string Platform { get; set; }

    // Grab's merchantID.
    public required string PlatformStoreId { get; set; }

    public Guid PosStoreId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class PlatformStoreTable : IEntityTypeConfiguration<PlatformStore>
{
    public void Configure(EntityTypeBuilder<PlatformStore> entity)
    {
        entity.ToTable("PlatformStores");
        entity.HasKey(link => link.Id).HasName("PK_PlatformStores");
        entity.HasAlternateKey(link => new { link.Platform, link.PlatformStoreId })
            .HasName("UQ_PlatformStores_Platform_PlatformStoreId");

        entity.Property(link => link.Platform).HasColumnType("varchar(20)");
        entity.Property(link => link.PlatformStoreId).HasColumnType("varchar(64)");
        entity.RowTimestamps(link => link.CreatedAt, link => link.UpdatedAt);

        entity.HasOne<PosStore>().WithMany()
            .HasForeignKey(link => link.PosStoreId)
            .HasPrincipalKey(store => store.PosStoreId)
            .HasConstraintName("FK_PlatformStores_PosStores_PosStoreId")
            .OnDelete(DeleteBehavior.NoAction);

        // A store's platform IDs, for releasing its parked orders; the foreign key.
        entity.HasIndex(link => link.PosStoreId).HasDatabaseName("IX_PlatformStores_PosStoreId");
    }
}
