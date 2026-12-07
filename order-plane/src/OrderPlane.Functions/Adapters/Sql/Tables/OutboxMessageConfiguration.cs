using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderPlane.Functions.Core.Outbox;

namespace OrderPlane.Functions.Adapters.Sql.Tables;

/// <summary>
/// <c>dbo.OutboxMessages</c>, as in the data model. <c>Id</c> is also the Service Bus <c>MessageId</c>.
/// </summary>
public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    private const string Table = "OutboxMessages";

    private const string ProcessingTypeCheck = """
        ProcessingType IN
                ('NEW_ORDER','EDIT','RETRY','RERUN','SETUP_RELEASE','REQUEUE','HEALTH_CHECK')
        """;

    private const string BodyCheck = """
        ISJSON(Body) = 1 AND JSON_VALUE(Body, '$.processingType') = ProcessingType
        """;

    public void Configure(EntityTypeBuilder<OutboxMessage> row)
    {
        row.ToTable(Table, AddChecks);
        row.HasKey(message => message.Id).HasName("PK_OutboxMessages");

        row.Property(message => message.Id).UseIdentityColumn(1000L, 1);
        row.Property(message => message.ProcessingType).HasConversion<CodeConverter<ProcessingType>>().HasColumnType("varchar(20)");
        row.Property(message => message.Body).HasColumnType("varchar(1000)");
        row.Property(message => message.ScheduledAt).HasColumnType(TimeColumns.Type).HasDefaultValueSql(TimeColumns.Now, "DF_OutboxMessages_ScheduledAt");
        row.Property(message => message.TraceParent).HasColumnType("char(55)");
        row.Property(message => message.SubmittedAt).HasColumnType(TimeColumns.Type);
        row.Property(message => message.SendFailureCount).HasDefaultValue((short)0, "DF_OutboxMessages_SendFailureCount");
        row.Property(message => message.LastSendError).HasColumnType("nvarchar(1000)");
        row.Property(message => message.CreatedAt).HasColumnType(TimeColumns.Type).HasDefaultValueSql(TimeColumns.Now, "DF_OutboxMessages_CreatedAt");

        row.HasOne<Order>()
            .WithMany()
            .HasForeignKey(message => message.OrderId)
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_OutboxMessages_Orders_OrderId");

        row.HasIndex(message => message.Id).HasFilter("SubmittedAt IS NULL").HasDatabaseName("IX_OutboxMessages_Unsent");
        row.HasIndex(message => message.OrderId).HasDatabaseName("IX_OutboxMessages_OrderId");
    }

    private static void AddChecks(TableBuilder<OutboxMessage> table)
    {
        table.HasCheckConstraint("CK_OutboxMessages_ProcessingType", ProcessingTypeCheck);
        table.HasCheckConstraint("CK_OutboxMessages_Body", BodyCheck);
        table.HasCheckConstraint("CK_OutboxMessages_SendFailureCount", "SendFailureCount >= 0");
        table.HasUtcCheck(Table, "ScheduledAt");
        table.HasUtcCheck(Table, "SubmittedAt");
        table.HasUtcCheck(Table, "CreatedAt");
    }
}
