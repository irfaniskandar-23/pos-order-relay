using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Azure.Messaging.ServiceBus;

/// <summary>
/// Reads the shared <c>orders</c> queue by peeking only, so tests running side by side never take each other's messages.
/// <see href="https://learn.microsoft.com/azure/service-bus-messaging/message-browsing"/>
/// </summary>
internal static class OrdersQueue
{
    private const string ConnectionName = "service-bus";

    private const string QueueName = "orders";

    private const int PageSize = 100;

    public static async Task SendAsync(DistributedApplication app, ServiceBusMessage message, CancellationToken ct)
    {
        string? connectionString = await app.GetConnectionStringAsync(ConnectionName, ct);
        await using ServiceBusClient client = new(connectionString);
        await using ServiceBusSender sender = client.CreateSender(QueueName);
        await sender.SendMessageAsync(message, ct);
    }

    public static async Task<IReadOnlyList<ServiceBusReceivedMessage>> FindAsync(DistributedApplication app, string messageId, CancellationToken ct)
    {
        string? connectionString = await app.GetConnectionStringAsync(ConnectionName, ct);
        await using ServiceBusClient client = new(connectionString);
        await using ServiceBusReceiver receiver = client.CreateReceiver(QueueName);

        List<ServiceBusReceivedMessage> found = [];
        IReadOnlyList<ServiceBusReceivedMessage> page = await receiver.PeekMessagesAsync(PageSize, cancellationToken: ct);
        while (page.Count > 0)
        {
            IEnumerable<ServiceBusReceivedMessage> matching = page.Where(message => message.MessageId == messageId);
            found.AddRange(matching);
            page = await receiver.PeekMessagesAsync(PageSize, cancellationToken: ct);
        }

        return found;
    }
}
