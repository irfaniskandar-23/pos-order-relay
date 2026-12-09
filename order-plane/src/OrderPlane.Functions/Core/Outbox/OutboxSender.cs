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
    ILogger<OutboxSender> logger) : IOutboxSender
{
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

        return allSent;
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

    private async Task<bool> TrySendAsync(PendingMessage message, CancellationToken cancellationToken)
    {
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
