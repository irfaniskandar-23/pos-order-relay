using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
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

    /// <summary>
    /// The size of <c>LastSendError</c>: only the latest error is kept (data model: OutboxMessages).
    /// </summary>
    private const int LastSendErrorLength = 1000;

    public async Task AddAsync(long orderId, OrderMessage message, DateTimeOffset? scheduledAt, CancellationToken cancellationToken)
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
        if (scheduledAt is not null)
        {
            row.ScheduledAt = scheduledAt.Value;
        }

        context.OutboxMessages.Add(row);

        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PendingMessage>> FindUnsentAsync(string platform, string platformOrderId, CancellationToken cancellationToken)
    {
        IQueryable<long> theOrder = context.Orders
            .Where(order => order.PlatformOrderId == platformOrderId && order.Platform == platform)
            .Select(order => order.Id);

        return await context.OutboxMessages
            .Where(row => row.SubmittedAt == null && theOrder.Contains(row.OrderId))
            .OrderBy(row => row.Id)
            .Select(row => new PendingMessage(row.Id, row.OrderId, row.Body, row.ScheduledAt, row.TraceParent))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Reads only the few unsent rows, through <c>IX_OutboxMessages_Unsent</c> (data model: indexes).
    /// </summary>
    public async Task<IReadOnlyList<PendingMessage>> FindAllUnsentAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken)
    {
        return await context.OutboxMessages
            .Where(row => row.SubmittedAt == null && row.CreatedAt < createdBefore)
            .OrderBy(row => row.Id)
            .Select(row => new PendingMessage(row.Id, row.OrderId, row.Body, row.ScheduledAt, row.TraceParent))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Only an unsent row changes, so a second sender's update finds nothing to do.
    /// </summary>
    public async Task MarkSubmittedAsync(long outboxId, CancellationToken cancellationToken)
    {
        await context.OutboxMessages
            .Where(row => row.Id == outboxId && row.SubmittedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.SubmittedAt, DateTimeOffset.UtcNow), cancellationToken);
    }

    /// <summary>
    /// Only an unsent row records it: the failure explains an order stuck in RECEIVED (data model: OutboxMessages).
    /// </summary>
    public async Task RecordSendFailureAsync(long outboxId, string error, CancellationToken cancellationToken)
    {
        string lastSendError = CutToColumn(error);

        await context.OutboxMessages
            .Where(row => row.Id == outboxId && row.SubmittedAt == null)
            .ExecuteUpdateAsync(setters => RecordFailure(setters, lastSendError), cancellationToken);
    }

    private static void RecordFailure(UpdateSettersBuilder<OutboxMessage> setters, string lastSendError)
    {
        setters.SetProperty(row => row.SendFailureCount, row => (short)(row.SendFailureCount + 1));
        setters.SetProperty(row => row.LastSendError, lastSendError);
    }

    private static string CutToColumn(string error)
    {
        if (error.Length <= LastSendErrorLength)
        {
            return error;
        }

        return error[..LastSendErrorLength];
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
