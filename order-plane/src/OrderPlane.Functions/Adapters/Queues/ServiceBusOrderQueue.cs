using System.Globalization;
using Azure.Messaging.ServiceBus;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Ports;

namespace OrderPlane.Functions.Adapters.Queues;

/// <summary>
/// The only code that sends to the orders queue (ADR-0026 §1). One sender, made once and shared.
/// <see href="https://learn.microsoft.com/azure/service-bus-messaging/service-bus-performance-improvements#reusing-factories-and-clients"/>
/// </summary>
public sealed class ServiceBusOrderQueue(ServiceBusClient client, TimeProvider time) : IOrderQueue, IAsyncDisposable
{
    public const string QueueName = "orders";

    private const string JsonContentType = "application/json";

    private readonly ServiceBusSender _sender = client.CreateSender(QueueName);

    /// <summary>
    /// The row's Id is the message's Id, so a resent copy leads back to the same row (data model: OutboxMessages).
    /// </summary>
    public async Task SendAsync(PendingMessage message, CancellationToken cancellationToken)
    {
        ServiceBusMessage serviceBusMessage = new(message.Body)
        {
            MessageId = message.Id.ToString(CultureInfo.InvariantCulture),
            ContentType = JsonContentType,
        };

        DateTimeOffset now = time.GetUtcNow();
        if (message.ScheduledAt > now)
        {
            await _sender.ScheduleMessageAsync(serviceBusMessage, message.ScheduledAt, cancellationToken);
            return;
        }

        await _sender.SendMessageAsync(serviceBusMessage, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _sender.DisposeAsync();
    }
}
