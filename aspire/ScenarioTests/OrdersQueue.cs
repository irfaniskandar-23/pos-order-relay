using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Azure.Messaging.ServiceBus;

/// <summary>
/// Sends to the shared <c>orders</c> queue, and reads its dead letters by peeking only, so tests never take each other's messages.
/// <see href="https://learn.microsoft.com/azure/service-bus-messaging/message-browsing"/>
/// </summary>
internal static class OrdersQueue
{
    private const string ConnectionName = "servicebus";

    private const string QueueName = "orders";

    private const int PageSize = 100;

    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

    public static async Task SendAsync(DistributedApplication app, ServiceBusMessage message, CancellationToken ct)
    {
        string? connectionString = await app.GetConnectionStringAsync(ConnectionName, ct);
        await using ServiceBusClient client = new(connectionString);
        await using ServiceBusSender sender = client.CreateSender(QueueName);
        await sender.SendMessageAsync(message, ct);
    }

    /// <summary>
    /// The processor settles messages on its own time, so this waits for the message to reach the dead-letter queue.
    /// <see href="https://learn.microsoft.com/azure/service-bus-messaging/service-bus-dead-letter-queues"/>
    /// </summary>
    public static async Task<IReadOnlyList<ServiceBusReceivedMessage>> FindDeadLetteredAsync(DistributedApplication app, string messageId, CancellationToken ct)
    {
        string? connectionString = await app.GetConnectionStringAsync(ConnectionName, ct);
        await using ServiceBusClient client = new(connectionString);
        ServiceBusReceiverOptions deadLetters = new()
        {
            SubQueue = SubQueue.DeadLetter,
        };
        await using ServiceBusReceiver receiver = client.CreateReceiver(QueueName, deadLetters);

        DateTimeOffset giveUpAt = DateTimeOffset.UtcNow + _patience;
        IReadOnlyList<ServiceBusReceivedMessage> found = await PeekAllAsync(receiver, messageId, ct);
        while (found.Count == 0 && DateTimeOffset.UtcNow < giveUpAt)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), ct);
            found = await PeekAllAsync(receiver, messageId, ct);
        }

        return found;
    }

    /// <summary>
    /// Peeking from the start each time, because a receiver's peek moves forward through the queue.
    /// </summary>
    private static async Task<IReadOnlyList<ServiceBusReceivedMessage>> PeekAllAsync(ServiceBusReceiver receiver, string messageId, CancellationToken ct)
    {
        List<ServiceBusReceivedMessage> found = [];
        long fromSequenceNumber = 0;
        IReadOnlyList<ServiceBusReceivedMessage> page = await receiver.PeekMessagesAsync(PageSize, fromSequenceNumber, ct);
        while (page.Count > 0)
        {
            IEnumerable<ServiceBusReceivedMessage> matching = page.Where(message => message.MessageId == messageId);
            found.AddRange(matching);
            fromSequenceNumber = page[^1].SequenceNumber + 1;
            page = await receiver.PeekMessagesAsync(PageSize, fromSequenceNumber, ct);
        }

        return found;
    }
}
