using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OrderPlane.Functions.Data;

// One payload a platform sent for an order: the original is version 1, each edit the next
// (data-model.md, dbo.OrderVersions). Insert-only.
public sealed class OrderVersion
{
    public long Id { get; set; }

    public long OrderId { get; set; }

    // Numbered per order by the webhook, in the order payloads were stored.
    public short Version { get; set; }

    // Read from the payload by the adapter. A version 1 edit means the original never arrived first.
    public bool IsEdit { get; set; }

    // The body exactly as received, never parsed and re-serialized, or the hash changes.
    public required string RawPayload { get; set; }

    // SHA-256 of RawPayload, computed by SQL, so it can never disagree with the payload.
    public byte[] PayloadHash { get; private set; } = [];

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class OrderVersionTable : IEntityTypeConfiguration<OrderVersion>
{
    public void Configure(EntityTypeBuilder<OrderVersion> entity)
    {
        entity.ToTable("OrderVersions");
        entity.HasKey(version => version.Id).HasName("PK_OrderVersions");
        // Also the key ProcessingResults points to.
        entity.HasAlternateKey(version => new { version.OrderId, version.Version }).HasName("UQ_OrderVersions_OrderId_Version");

        // UTF-8 in varchar: the stored bytes are the bytes received. IsUnicode makes EF send the value as nvarchar,
        // which SQL Server converts to UTF-8 losslessly. A varchar parameter would first be converted to the
        // database's default code page, turning Chinese characters into "?" (data-model.md, DBA notes):
        // https://learn.microsoft.com/ef/core/providers/sql-server/columns#unicode-and-utf-8
        entity.Property(version => version.RawPayload)
            .HasColumnType("varchar(max)")
            .UseCollation("Latin1_General_100_CI_AS_SC_UTF8")
            .IsUnicode();
        entity.Property(version => version.PayloadHash)
            .HasColumnType("binary(32)")
            .HasComputedColumnSql("CAST(HASHBYTES('SHA2_256', RawPayload) AS binary(32))", stored: true);
        entity.UtcTime(version => version.CreatedAt).DefaultsToNow();

        entity.Check("Version", "Version >= 1");
        // A resend without the edit flag never creates a version.
        entity.Check("IsEdit", "Version = 1 OR IsEdit = 1");

        entity.HasOne<Order>().WithMany()
            .HasForeignKey(version => version.OrderId)
            .HasConstraintName("FK_OrderVersions_Orders_OrderId")
            .OnDelete(DeleteBehavior.NoAction);

        // The same payload for the same order: the duplicate guard for edits.
        entity.HasIndex(version => new { version.OrderId, version.PayloadHash })
            .IsUnique()
            .HasDatabaseName("UQ_OrderVersions_OrderId_PayloadHash");
    }
}
