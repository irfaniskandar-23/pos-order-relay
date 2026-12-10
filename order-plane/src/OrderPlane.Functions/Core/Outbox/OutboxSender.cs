using System.Diagnostics;
using Microsoft.Extensions.Logging;
using OrderPlane.Functions.Core.Ports;

namespace OrderPlane.Functions.Core.Outbox;

/// <summary>
/// Sends an order's unsent rows, marks each one submitted and the order queued (ADR-0003 §2 steps 5–6, §5).
/// </summary>
public sealed class OutboxSender(
    IOutboxRepository outbox,
    IOrderRepository orders,
    IUnitOfWork unitOfWork,
    IOrderQueue queue,
    ISweepRequests sweepRequests,
    ILogger<OutboxSender> logger) : IOutboxSender
{
    /// <summary>
    /// Named after the app, the source the service defaults already trace.
    /// </summary>
    private static readonly ActivitySource _tracing = new(typeof(OutboxSender).Assembly.GetName().Name!);

    /// <summary>
    /// The order is already saved, so a failure here is logged, answered <c>false</c>, and the row waits.
    /// </summary>
    public async Task<bool> SendUnsentAsync(string platform, string platformOrderId, CancellationToken cancellationToken)
    {
        bool allSent = false;
        try
        {
            IReadOnlyList<PendingMessage> unsent = await outbox.FindUnsentAsync(platform, platformOrderId, cancellationToken);
            allSent = await SendEachAsync(unsent, cancellationToken);
        }
        catch (Exception exception) when (!IsCancelled(exception, cancellationToken))
        {
            logger.LogWarning(exception, "Order {Platform}:{PlatformOrderId} is saved, but its messages weren't all sent", platform, platformOrderId);
        }

        if (!allSent)
        {
            await RequestSweepAsync(cancellationToken);
        }

        return allSent;
    }

    public async Task<bool> SendAllUnsentAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken)
    {
        try
        {
            IReadOnlyList<PendingMessage> unsent = await outbox.FindAllUnsentAsync(createdBefore, cancellationToken);
            return await SendEachAsync(unsent, cancellationToken);
        }
        catch (Exception exception) when (!IsCancelled(exception, cancellationToken))
        {
            logger.LogWarning(exception, "The sweep couldn't send every unsent outbox row");
            return false;
        }
    }

    /// <summary>
    /// A request that can't be posted is only logged: the next processor run or the daily sweep sends the row.
    /// </summary>
    private async Task RequestSweepAsync(CancellationToken cancellationToken)
    {
        try
        {
            await sweepRequests.RequestSweepAsync(cancellationToken);
        }
        catch (Exception exception) when (!IsCancelled(exception, cancellationToken))
        {
            logger.LogWarning(exception, "A sweep request couldn't be posted");
        }
    }

    /// <summary>
    /// The first failed send stops the rest: they'd meet the same queue.
    /// </summary>
    private async Task<bool> SendEachAsync(IReadOnlyList<PendingMessage> unsent, CancellationToken cancellationToken)
    {
        foreach (PendingMessage message in unsent)
        {
            bool sent = await TrySendAsync(message, cancellationToken);
            if (!sent)
            {
                return false;
            }

            await unitOfWork.RunInTransactionAsync(attempt => MarkSentAsync(message, attempt), cancellationToken);
        }

        return true;
    }

    /// <summary>
    /// The send joins the trace of the change that wrote the row (data model: OutboxMessages).
    /// </summary>
    private async Task<bool> TrySendAsync(PendingMessage message, CancellationToken cancellationToken)
    {
        using Activity? activity = StartSendActivity(message);
        try
        {
            await queue.SendAsync(message, cancellationToken);
            return true;
        }
        catch (Exception exception) when (!IsCancelled(exception, cancellationToken))
        {
            logger.LogWarning(exception, "Outbox message {OutboxId} for order {OrderId} wasn't sent", message.Id, message.OrderId);
            await outbox.RecordSendFailureAsync(message.Id, exception.Message, cancellationToken);
            return false;
        }
    }

    /// <summary>
    /// A writer's send already runs in the row's trace; only another run, such as the sweep, needs a new span.
    /// </summary>
    private static Activity? StartSendActivity(PendingMessage message)
    {
        bool parsed = ActivityContext.TryParse(message.TraceParent, null, out ActivityContext parent);
        if (!parsed)
        {
            return null;
        }

        Activity? current = Activity.Current;
        if (current is not null && current.TraceId == parent.TraceId)
        {
            return null;
        }

        return _tracing.StartActivity("Send outbox message", ActivityKind.Producer, parent);
    }

    private async Task MarkSentAsync(PendingMessage message, CancellationToken cancellationToken)
    {
        await outbox.MarkSubmittedAsync(message.Id, cancellationToken);
        await orders.MarkQueuedAsync(message.OrderId, cancellationToken);
    }

    private static bool IsCancelled(Exception exception, CancellationToken cancellationToken)
    {
        return exception is OperationCanceledException && cancellationToken.IsCancellationRequested;
    }
}
