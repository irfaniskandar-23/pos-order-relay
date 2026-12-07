using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Core.Rules;

namespace OrderPlane.Functions.Adapters.Sql.Tables;

/// <summary>
/// <c>dbo.ProcessingResults</c>, as in the data model.
/// </summary>
public sealed class ProcessingResultConfiguration : IEntityTypeConfiguration<ProcessingResult>
{
    private const string Table = "ProcessingResults";

    private const string PosCallCheck = """
               (PosCall = 'NOT_CALLED' AND PosHttpResponseStatusCode IS NULL     AND IdempotencyKey IS NULL
                                       AND PosCallDurationMs IS NULL             AND AttemptNumber IS NULL)
            OR (PosCall = 'NO_ANSWER'  AND PosHttpResponseStatusCode IS NULL     AND IdempotencyKey IS NOT NULL
                                       AND PosCallDurationMs IS NOT NULL)
            OR (PosCall = 'ANSWERED'   AND PosHttpResponseStatusCode IS NOT NULL AND IdempotencyKey IS NOT NULL
                                       AND PosCallDurationMs IS NOT NULL)
        """;

    private const string ResultStatusCheck = """
        ResultStatus IN
                ('COMPLETED','RETRY_SCHEDULED','REJECTED','REQUIRE_SETUP','FAILED')
        """;

    public void Configure(EntityTypeBuilder<ProcessingResult> row)
    {
        row.ToTable(Table, AddChecks);
        row.HasKey(result => result.Id).HasName("PK_ProcessingResults");

        row.Property(result => result.PosCall).HasConversion<CodeConverter<PosCall>>().HasColumnType("varchar(20)");
        row.Property(result => result.IdempotencyKey).HasColumnType("varchar(128)");
        row.Property(result => result.ResultStatus).HasConversion<CodeConverter<OrderStatus>>().HasColumnType("varchar(20)");
        row.Property(result => result.ReasonCode).HasColumnType("varchar(50)");
        row.Property(result => result.ErrorDetail).HasColumnType("nvarchar(2000)");
        row.Property(result => result.TraceId).HasColumnType("char(32)");
        row.Property(result => result.CreatedAt).HasColumnType(TimeColumns.Type).HasDefaultValueSql(TimeColumns.Now, "DF_ProcessingResults_CreatedAt");

        row.HasOne<Order>()
            .WithMany()
            .HasForeignKey(result => result.OrderId)
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_ProcessingResults_Orders_OrderId");

        row.HasOne<OrderVersion>()
            .WithMany()
            .HasForeignKey(result => new { result.OrderId, result.Version })
            .HasPrincipalKey(version => new { version.OrderId, version.Version })
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_ProcessingResults_OrderVersions_OrderId_Version");

        row.HasIndex(result => result.OrderId).HasDatabaseName("IX_ProcessingResults_OrderId");
    }

    private static void AddChecks(TableBuilder<ProcessingResult> table)
    {
        table.HasCheckConstraint("CK_ProcessingResults_PosCall", PosCallCheck);
        table.HasCheckConstraint("CK_ProcessingResults_PosHttpResponseStatusCode", "PosHttpResponseStatusCode BETWEEN 100 AND 599");
        table.HasCheckConstraint("CK_ProcessingResults_PosCallDurationMs", "PosCallDurationMs >= 0");
        table.HasCheckConstraint("CK_ProcessingResults_ResultStatus", ResultStatusCheck);
        table.HasCheckConstraint("CK_ProcessingResults_ReasonCode", "ResultStatus = 'COMPLETED' OR ReasonCode IS NOT NULL");
        table.HasCheckConstraint("CK_ProcessingResults_AttemptNumber", "AttemptNumber >= 1");
        table.HasUtcCheck(Table, "CreatedAt");
    }
}
