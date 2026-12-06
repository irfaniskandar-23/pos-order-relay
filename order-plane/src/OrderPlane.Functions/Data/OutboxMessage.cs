using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OrderPlane.Functions.Data;

// One message to send to the orders queue, written in the same transaction as the change that needs it
// (data-model.md, dbo.OutboxMessages; ADR-0003 §5). A message can be late but never lost.
public sealed class OutboxMessage
{
    // Also the Service Bus MessageId, sent as text, so a resent copy carries the same one.
    public long Id { get; set; }

    public long OrderId { get; set; }

    public ProcessingType ProcessingType { get; set; }

    // An exact record of what was sent.
    public required string Body { get; set; }

    // When the processor should receive it: now for most types, later for RETRY and HEALTH_CHECK.
    public DateTimeOffset ScheduledAt { get; set; }

    // The W3C traceparent of the operation that wrote the row, so the sweep keeps the order's journey one trace.
    public string? TraceParent { get; set; }

    // When Service Bus accepted it. Empty until then: the sweep's only filter.
    public DateTimeOffset? SubmittedAt { get; set; }

    public short SendFailureCount { get; set; }

    // The latest send failure, cut to length.
    public string? LastSendError { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class OutboxMessageTable : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> entity)
    {
        entity.ToTable("OutboxMessages");
        entity.HasKey(message => message.Id).HasName("PK_OutboxMessages");
        // Numbering starts at 1000, the owner's choice.
        entity.Property(message => message.Id).UseIdentityColumn(1000, 1);

        entity.Property(message => message.ProcessingType).HasColumnType("varchar(20)").HasConversion<CodeConverter<ProcessingType>>();
        entity.Property(message => message.Body).HasColumnType("varchar(1000)");
        entity.UtcTime(message => message.ScheduledAt).DefaultsToNow();
        entity.Property(message => message.TraceParent).HasColumnType("char(55)");
        entity.UtcTime(message => message.SubmittedAt);
        entity.Property(message => message.SendFailureCount).DefaultsTo((short)0);
        entity.Property(message => message.LastSendError).HasColumnType("nvarchar(1000)");
        entity.UtcTime(message => message.CreatedAt).DefaultsToNow();

        entity.Check("ProcessingType", "ProcessingType IN ('NEW_ORDER','EDIT','RETRY','RERUN','SETUP_RELEASE','REQUEUE','HEALTH_CHECK')");
        // Valid JSON, and its copy of the processing type equals the column.
        entity.Check("Body", "ISJSON(Body) = 1 AND JSON_VALUE(Body, '$.processingType') = ProcessingType");
        entity.Check("SendFailureCount", "SendFailureCount >= 0");

        entity.HasOne<Order>().WithMany()
            .HasForeignKey(message => message.OrderId)
            .HasConstraintName("FK_OutboxMessages_Orders_OrderId")
            .OnDelete(DeleteBehavior.NoAction);

        // The sweep: only the few unsent rows, however big the table grows.
        entity.HasIndex(message => message.Id)
            .HasFilter("SubmittedAt IS NULL")
            .HasDatabaseName("IX_OutboxMessages_Unsent");
        // The order's timeline; the foreign key.
        entity.HasIndex(message => message.OrderId).HasDatabaseName("IX_OutboxMessages_OrderId");
    }
}
