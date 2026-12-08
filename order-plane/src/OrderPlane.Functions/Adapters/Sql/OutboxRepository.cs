using System.Diagnostics;
using System.Text.Json;
using OrderPlane.Functions.Adapters.Sql.Tables;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.Functions.Models.Queues;

namespace OrderPlane.Functions.Adapters.Sql;

/// <summary>
/// The outbox's rows (ADR-0003 §5). It never commits: the unit of work does.
/// </summary>
public sealed class OutboxRepository(RelayDbContext context) : IOutboxRepository
{
    /// <summary>
    /// A W3C <c>traceparent</c> is always 55 characters, the column's size.
    /// <see href="https://www.w3.org/TR/trace-context/#traceparent-header"/>
    /// </summary>
    private const int TraceParentLength = 55;

    public async Task AddAsync(long orderId, OrderMessage message, CancellationToken cancellationToken)
    {
        string processingType = CodeConverter<ProcessingType>.ToCode(message.ProcessingType);
        OrderMessageDto body = new(message.Platform, message.PlatformOrderId, message.PlatformShortOrderNumber, processingType);

        OutboxMessage row = new()
        {
            OrderId = orderId,
            ProcessingType = message.ProcessingType,
            Body = JsonSerializer.Serialize(body),
            TraceParent = CurrentTraceParent(),
        };
        context.OutboxMessages.Add(row);

        await context.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// The trace of the operation writing the row, so a later sweep continues it (data model: OutboxMessages).
    /// </summary>
    private static string? CurrentTraceParent()
    {
        Activity? activity = Activity.Current;
        if (activity is null || activity.IdFormat != ActivityIdFormat.W3C)
        {
            return null;
        }

        string? traceParent = activity.Id;
        if (traceParent is null || traceParent.Length != TraceParentLength)
        {
            return null;
        }

        return traceParent;
    }
}
