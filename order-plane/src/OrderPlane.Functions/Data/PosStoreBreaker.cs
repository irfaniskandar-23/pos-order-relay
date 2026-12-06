using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OrderPlane.Functions.Data;

// A POS store's circuit breaker (data-model.md, dbo.PosStoreBreakers; ADR-0003 §9). Created with its store,
// so the processor only ever updates it.
public sealed class PosStoreBreaker
{
    public int Id { get; set; }

    public Guid PosStoreId { get; set; }

    public bool IsOpen { get; set; }

    // "POS down" results in a row. Any success resets it.
    public short ConsecutiveFailureCount { get; set; }

    // Set exactly while open.
    public DateTimeOffset? OpenedAt { get; set; }

    // Set exactly while open.
    public DateTimeOffset? NextHealthCheckAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class PosStoreBreakerTable : IEntityTypeConfiguration<PosStoreBreaker>
{
    public void Configure(EntityTypeBuilder<PosStoreBreaker> entity)
    {
        entity.ToTable("PosStoreBreakers");
        entity.HasKey(breaker => breaker.Id).HasName("PK_PosStoreBreakers");
        entity.HasAlternateKey(breaker => breaker.PosStoreId).HasName("UQ_PosStoreBreakers_PosStoreId");

        entity.Property(breaker => breaker.IsOpen).DefaultsTo(false);
        entity.Property(breaker => breaker.ConsecutiveFailureCount).DefaultsTo((short)0);
        entity.UtcTime(breaker => breaker.OpenedAt);
        entity.UtcTime(breaker => breaker.NextHealthCheckAt);
        entity.RowTimestamps(breaker => breaker.CreatedAt, breaker => breaker.UpdatedAt);

        entity.Check("ConsecutiveFailureCount", "ConsecutiveFailureCount >= 0");
        entity.Check("IsOpen", """
               (IsOpen = 1 AND OpenedAt IS NOT NULL AND NextHealthCheckAt IS NOT NULL)
            OR (IsOpen = 0 AND OpenedAt IS NULL     AND NextHealthCheckAt IS NULL)
            """);

        entity.HasOne<PosStore>().WithMany()
            .HasForeignKey(breaker => breaker.PosStoreId)
            .HasPrincipalKey(store => store.PosStoreId)
            .HasConstraintName("FK_PosStoreBreakers_PosStores_PosStoreId")
            .OnDelete(DeleteBehavior.NoAction);
    }
}
