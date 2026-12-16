using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Ports;

namespace OrderPlane.Functions.Core.Ingest;

/// <summary>
/// The webhook's use case: save the order with its message in one transaction, then send it (ADR-0003 §2–3).
/// </summary>
public sealed class IngestService(
    IPlatformAdapters adapters,
    IOrderRepository orders,
    IOutboxRepository outbox,
    IUnitOfWork unitOfWork,
    IOutboxSender sender,
    ILogger<IngestService> logger)
{
    /// <summary>
    /// Saved anyway, but logged, so payload sizes are measured rather than guessed (ADR-0003, Consequences).
    /// </summary>
    private const int LargePayloadBytes = 256 * 1024;

    public async Task<IngestOutcome> IngestAsync(string platform, string rawBody, CancellationToken cancellationToken)
    {
        IPlatformAdapter? adapter = adapters.Find(platform);
        if (adapter is null)
        {
            return IngestOutcome.UnknownPlatform;
        }

        logger.LogInformation("Received a {Platform} order body: {Body}", adapter.Platform, rawBody);

        EnvelopeReading reading = adapter.ReadEnvelope(rawBody);
        if (reading.Envelope is null)
        {
            logger.LogWarning("Refused an unreadable {Platform} order: {Problem}", adapter.Platform, reading.Problem);
            return IngestOutcome.Unreadable;
        }

        InboundEnvelope envelope = reading.Envelope;
        OrderKeyTag.AddToCurrentSpan(adapter.Platform, envelope.PlatformOrderId);
        WarnIfLarge(adapter.Platform, envelope, rawBody);

        IngestOutcome outcome = await SaveAsync(adapter.Platform, envelope, rawBody, cancellationToken);
        await sender.SendUnsentAsync(adapter.Platform, envelope.PlatformOrderId, cancellationToken);
        return outcome;
    }

    /// <summary>
    /// Saved or already stored: either way the order is ours, and its unsent rows go next (ADR-0003 §3).
    /// </summary>
    private async Task<IngestOutcome> SaveAsync(string platform, InboundEnvelope envelope, string rawBody, CancellationToken cancellationToken)
    {
        if (envelope.IsEdit)
        {
            return await SaveEditAsync(platform, envelope, rawBody, cancellationToken);
        }

        return await SaveNewOrderAsync(platform, envelope, rawBody, cancellationToken);
    }

    /// <summary>
    /// A resend of an order we have, without the edit flag, is ignored (ADR-0003 §3).
    /// </summary>
    private async Task<IngestOutcome> SaveNewOrderAsync(string platform, InboundEnvelope envelope, string rawBody, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.RunInTransactionAsync(attempt => AddOrderWithMessageAsync(platform, envelope, rawBody, attempt), cancellationToken);
        }
        catch (OrderAlreadyStoredException)
        {
            logger.LogInformation("Order {Platform}:{PlatformOrderId} is already stored", platform, envelope.PlatformOrderId);
            return IngestOutcome.AlreadyStored;
        }

        logger.LogInformation("Saved order {Platform}:{PlatformOrderId}", platform, envelope.PlatformOrderId);
        return IngestOutcome.Saved;
    }

    /// <summary>
    /// If another call saves the original first, the edit runs once more and finds it.
    /// </summary>
    private async Task<IngestOutcome> SaveEditAsync(string platform, InboundEnvelope envelope, string rawBody, CancellationToken cancellationToken)
    {
        try
        {
            return await TrySaveEditAsync(platform, envelope, rawBody, cancellationToken);
        }
        catch (OrderAlreadyStoredException)
        {
            logger.LogInformation("Order {Platform}:{PlatformOrderId} was saved by another call; saving the edit again", platform, envelope.PlatformOrderId);
            return await TrySaveEditAsync(platform, envelope, rawBody, cancellationToken);
        }
    }

    /// <summary>
    /// A repeated or older edit fails on the payload's unique key, and its whole transaction rolls back (ADR-0003 §3).
    /// </summary>
    private async Task<IngestOutcome> TrySaveEditAsync(string platform, InboundEnvelope envelope, string rawBody, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.RunInTransactionAsync(attempt => SaveEditStepsAsync(platform, envelope, rawBody, attempt), cancellationToken);
        }
        catch (PayloadAlreadyStoredException)
        {
            logger.LogInformation("Edit of {Platform}:{PlatformOrderId} is already stored", platform, envelope.PlatformOrderId);
            return IngestOutcome.AlreadyStored;
        }

        logger.LogInformation("Saved an edit of order {Platform}:{PlatformOrderId}", platform, envelope.PlatformOrderId);
        return IngestOutcome.Saved;
    }

    /// <summary>
    /// An edit whose original hasn't arrived yet is saved as the first version (ADR-0003 §3).
    /// </summary>
    private async Task SaveEditStepsAsync(string platform, InboundEnvelope envelope, string rawBody, CancellationToken cancellationToken)
    {
        long? orderId = await orders.RestartForEditAsync(platform, envelope.PlatformOrderId, cancellationToken);
        if (orderId is null)
        {
            await AddOrderWithMessageAsync(platform, envelope, rawBody, cancellationToken);
            return;
        }

        await orders.AddEditVersionAsync(orderId.Value, rawBody, cancellationToken);

        OrderMessage message = MessageFor(platform, envelope, ProcessingType.Edit);
        await outbox.AddAsync(orderId.Value, message, null, cancellationToken);
    }

    private async Task AddOrderWithMessageAsync(string platform, InboundEnvelope envelope, string rawBody, CancellationToken cancellationToken)
    {
        long orderId = await orders.AddOrderAsync(platform, envelope, rawBody, cancellationToken);

        OrderMessage message = MessageFor(platform, envelope, ProcessingType.NewOrder);
        await outbox.AddAsync(orderId, message, null, cancellationToken);
    }

    private static OrderMessage MessageFor(string platform, InboundEnvelope envelope, ProcessingType processingType)
    {
        return new OrderMessage(platform, envelope.PlatformOrderId, envelope.PlatformShortOrderNumber, processingType);
    }

    private void WarnIfLarge(string platform, InboundEnvelope envelope, string rawBody)
    {
        int bytes = Encoding.UTF8.GetByteCount(rawBody);
        if (bytes > LargePayloadBytes)
        {
            logger.LogWarning("Order {Platform}:{PlatformOrderId} has a large payload: {Bytes} bytes", platform, envelope.PlatformOrderId, bytes);
        }
    }
}
