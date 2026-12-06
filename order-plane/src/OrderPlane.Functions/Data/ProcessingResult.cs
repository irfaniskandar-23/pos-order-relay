using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OrderPlane.Functions.Data;

// One processor run that reached a result, whether or not it called the POS (data-model.md,
// dbo.ProcessingResults). Insert-only. Our own failures never write a row.
public sealed class ProcessingResult
{
    public long Id { get; set; }

    public long OrderId { get; set; }

    // The version this run tried to sync.
    public short Version { get; set; }

    // Which of the three shapes this row has: never called, answered, or no answer.
    public PosCall PosCall { get; set; }

    // Set exactly when the POS answered.
    public short? PosHttpResponseStatusCode { get; set; }

    // Exactly what was sent, so it can be matched against the POS's logs. Not unique: retries reuse it.
    public string? IdempotencyKey { get; set; }

    public int? PosCallDurationMs { get; set; }

    // The status this result leads to.
    public OrderStatus ResultStatus { get; set; }

    public string? ReasonCode { get; set; }

    // Which try this was, if it counted.
    public short? AttemptNumber { get; set; }

    // The POS's error text, or the error message, cut to length. May hold customer data.
    public string? ErrorDetail { get; set; }

    // The W3C trace ID of the run.
    public string? TraceId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class ProcessingResultTable : IEntityTypeConfiguration<ProcessingResult>
{
    public void Configure(EntityTypeBuilder<ProcessingResult> entity)
    {
        entity.ToTable("ProcessingResults");
        entity.HasKey(result => result.Id).HasName("PK_ProcessingResults");

        entity.Property(result => result.PosCall).HasColumnType("varchar(20)").HasConversion<CodeConverter<PosCall>>();
        entity.Property(result => result.IdempotencyKey).HasColumnType("varchar(128)");
        entity.Property(result => result.ResultStatus).HasColumnType("varchar(20)").HasConversion<CodeConverter<OrderStatus>>();
        entity.Property(result => result.ReasonCode).HasColumnType("varchar(50)");
        entity.Property(result => result.ErrorDetail).HasColumnType("nvarchar(2000)");
        entity.Property(result => result.TraceId).HasColumnType("char(32)");
        entity.UtcTime(result => result.CreatedAt).DefaultsToNow();

        // Which columns each of the three shapes has.
        entity.Check("PosCall", """
               (PosCall = 'NOT_CALLED' AND PosHttpResponseStatusCode IS NULL     AND IdempotencyKey IS NULL
                                       AND PosCallDurationMs IS NULL             AND AttemptNumber IS NULL)
            OR (PosCall = 'NO_ANSWER'  AND PosHttpResponseStatusCode IS NULL     AND IdempotencyKey IS NOT NULL
                                       AND PosCallDurationMs IS NOT NULL)
            OR (PosCall = 'ANSWERED'   AND PosHttpResponseStatusCode IS NOT NULL AND IdempotencyKey IS NOT NULL
                                       AND PosCallDurationMs IS NOT NULL)
            """);
        entity.Check("PosHttpResponseStatusCode", "PosHttpResponseStatusCode BETWEEN 100 AND 599");
        entity.Check("PosCallDurationMs", "PosCallDurationMs >= 0");
        entity.Check("ResultStatus", "ResultStatus IN ('COMPLETED','RETRY_SCHEDULED','REJECTED','REQUIRE_SETUP','FAILED')");
        entity.Check("ReasonCode", "ResultStatus = 'COMPLETED' OR ReasonCode IS NOT NULL");
        entity.Check("AttemptNumber", "AttemptNumber >= 1");

        entity.HasOne<Order>().WithMany()
            .HasForeignKey(result => result.OrderId)
            .HasConstraintName("FK_ProcessingResults_Orders_OrderId")
            .OnDelete(DeleteBehavior.NoAction);
        entity.HasOne<OrderVersion>().WithMany()
            .HasForeignKey(result => new { result.OrderId, result.Version })
            .HasPrincipalKey(version => new { version.OrderId, version.Version })
            .HasConstraintName("FK_ProcessingResults_OrderVersions_OrderId_Version")
            .OnDelete(DeleteBehavior.NoAction);

        // The order's timeline; the foreign keys.
        entity.HasIndex(result => result.OrderId).HasDatabaseName("IX_ProcessingResults_OrderId");
    }
}
