using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OrderPlane.Functions.Adapters.Sql.Tables;

/// <summary>
/// <c>dbo.OrderVersions</c>, as in the data model.
/// </summary>
public sealed class OrderVersionConfiguration : IEntityTypeConfiguration<OrderVersion>
{
    private const string Table = "OrderVersions";

    /// <summary>
    /// The payload goes as <c>nvarchar</c>, so nothing becomes <c>?</c>. The hash is written once, so it may be a key.
    /// <see href="https://learn.microsoft.com/ef/core/providers/sql-server/columns#unicode-and-utf-8"/>
    /// </summary>
    public void Configure(EntityTypeBuilder<OrderVersion> row)
    {
        row.ToTable(Table, AddChecks);
        row.HasKey(version => version.Id).HasName("PK_OrderVersions");
        row.HasAlternateKey(version => new { version.OrderId, version.Version }).HasName("UQ_OrderVersions_OrderId_Version");
        row.HasAlternateKey(version => new { version.OrderId, version.PayloadHash }).HasName("UQ_OrderVersions_OrderId_PayloadHash");

        row.Property(version => version.RawPayload)
            .HasColumnType("varchar(max)")
            .UseCollation("Latin1_General_100_CI_AS_SC_UTF8")
            .IsUnicode();
        row.Property(version => version.PayloadHash)
            .HasColumnType("binary(32)")
            .HasComputedColumnSql("CAST(HASHBYTES('SHA2_256', RawPayload) AS binary(32))", stored: true)
            .ValueGeneratedOnAdd()
            .Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
        row.Property(version => version.CreatedAt).HasColumnType(TimeColumns.Type).HasDefaultValueSql(TimeColumns.Now, "DF_OrderVersions_CreatedAt");

        row.HasOne<Order>()
            .WithMany()
            .HasForeignKey(version => version.OrderId)
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_OrderVersions_Orders_OrderId");
    }

    private static void AddChecks(TableBuilder<OrderVersion> table)
    {
        table.HasCheckConstraint("CK_OrderVersions_Version", "Version >= 1");
        table.HasCheckConstraint("CK_OrderVersions_IsEdit", "Version = 1 OR IsEdit = 1");
        table.HasUtcCheck(Table, "CreatedAt");
    }
}
