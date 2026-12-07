using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OrderPlane.Functions.Adapters.Sql.Tables;

/// <summary>
/// <c>dbo.PosStoreBreakers</c>, as in the data model.
/// </summary>
public sealed class PosStoreBreakerConfiguration : IEntityTypeConfiguration<PosStoreBreaker>
{
    private const string Table = "PosStoreBreakers";

    private const string IsOpenCheck = """
               (IsOpen = 1 AND OpenedAt IS NOT NULL AND NextHealthCheckAt IS NOT NULL)
            OR (IsOpen = 0 AND OpenedAt IS NULL     AND NextHealthCheckAt IS NULL)
        """;

    public void Configure(EntityTypeBuilder<PosStoreBreaker> row)
    {
        row.ToTable(Table, AddChecks);
        row.HasKey(breaker => breaker.Id).HasName("PK_PosStoreBreakers");
        row.HasAlternateKey(breaker => breaker.PosStoreId).HasName("UQ_PosStoreBreakers_PosStoreId");

        row.Property(breaker => breaker.IsOpen).HasDefaultValue(false, "DF_PosStoreBreakers_IsOpen");
        row.Property(breaker => breaker.ConsecutiveFailureCount).HasDefaultValue((short)0, "DF_PosStoreBreakers_ConsecutiveFailureCount");
        row.Property(breaker => breaker.OpenedAt).HasColumnType(TimeColumns.Type);
        row.Property(breaker => breaker.NextHealthCheckAt).HasColumnType(TimeColumns.Type);
        row.Property(breaker => breaker.CreatedAt).HasColumnType(TimeColumns.Type).HasDefaultValueSql(TimeColumns.Now, "DF_PosStoreBreakers_CreatedAt");
        row.Property(breaker => breaker.UpdatedAt).HasColumnType(TimeColumns.Type).HasDefaultValueSql(TimeColumns.Now, "DF_PosStoreBreakers_UpdatedAt");

        row.HasOne<PosStore>()
            .WithMany()
            .HasForeignKey(breaker => breaker.PosStoreId)
            .HasPrincipalKey(store => store.PosStoreId)
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_PosStoreBreakers_PosStores_PosStoreId");
    }

    private static void AddChecks(TableBuilder<PosStoreBreaker> table)
    {
        table.HasCheckConstraint("CK_PosStoreBreakers_ConsecutiveFailureCount", "ConsecutiveFailureCount >= 0");
        table.HasCheckConstraint("CK_PosStoreBreakers_IsOpen", IsOpenCheck);
        table.HasUtcCheck(Table, "OpenedAt");
        table.HasUtcCheck(Table, "NextHealthCheckAt");
        table.HasUtcCheck(Table, "CreatedAt");
        table.HasUtcCheck(Table, "UpdatedAt");
    }
}
