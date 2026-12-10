using Azure.Messaging.ServiceBus;
using OrderPlane.Functions.Adapters.Queues;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Recovery;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// The queue adapter against the Service Bus emulator: send now, and send for later (ADR-0026 §4).
/// </summary>
public sealed class OrderQueueTests(OrderQueueEmulator emulator) : IClassFixture<OrderQueueEmulator>
{
    private const string Body = """{"platform":"grab","platformOrderId":"123-CYNKLPCVRN5","platformShortOrderNumber":"GF-123","processingType":"NEW_ORDER"}""";

    [Fact]
    public async Task A_message_goes_out_with_its_row_id_and_body()
    {
        long outboxId = Random.Shared.NextInt64(1000, long.MaxValue);
        await using ServiceBusClient client = new(emulator.ConnectionString);
        await using ServiceBusOrderQueue queue = new(client, TimeProvider.System);

        await queue.SendAsync(new PendingMessage(outboxId, 7, Body, DateTimeOffset.UtcNow, null), Ct);

        ServiceBusReceivedMessage received = await ReceiveAsync(client, outboxId);
        Assert.Equal(Body, received.Body.ToString());
        Assert.Equal("application/json", received.ContentType);
    }

    [Fact]
    public async Task A_future_message_is_scheduled_for_its_time()
    {
        long outboxId = Random.Shared.NextInt64(1000, long.MaxValue);
        DateTimeOffset later = DateTimeOffset.UtcNow.AddMinutes(10);
        await using ServiceBusClient client = new(emulator.ConnectionString);
        await using ServiceBusOrderQueue queue = new(client, TimeProvider.System);

        await queue.SendAsync(new PendingMessage(outboxId, 7, Body, later, null), Ct);

        ServiceBusReceivedMessage peeked = await PeekAsync(client, outboxId);
        Assert.Equal(ServiceBusMessageState.Scheduled, peeked.State);
        Assert.Equal(later.ToUnixTimeSeconds(), peeked.ScheduledEnqueueTime.ToUnixTimeSeconds());
    }

    /// <summary>
    /// Its arrival is what the metric alert sees; its body holds the counts for whoever looks (M2 design).
    /// </summary>
    [Fact]
    public async Task The_daily_check_alert_lands_on_its_queue_with_the_counts()
    {
        await using ServiceBusClient client = new(emulator.ConnectionString);
        await using ServiceBusAlerts alerts = new(client);
        StoreFailureRate store = new("grab", "1-CYNGRUNGSBCCC", 10, 3);

        await alerts.RaiseDailyCheckAsync(new DailyCheckFindings(new DateOnly(2026, 12, 10), 2, [store]), Ct);

        await using ServiceBusReceiver receiver = client.CreateReceiver(ServiceBusAlerts.QueueName);
        ServiceBusReceivedMessage? message = await receiver.ReceiveMessageAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.NotNull(message);
        await receiver.CompleteMessageAsync(message, Ct);
        Assert.Equal(
            """{"day":"2026-12-10","stuckCount":2,"storesAboveThreshold":[{"platform":"grab","platformStoreId":"1-CYNGRUNGSBCCC","received":10,"failed":3}]}""",
            message.Body.ToString());
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// The queue is shared by the tests, so each looks for its own message by Id.
    /// </summary>
    private static async Task<ServiceBusReceivedMessage> ReceiveAsync(ServiceBusClient client, long outboxId)
    {
        await using ServiceBusReceiver receiver = client.CreateReceiver(ServiceBusOrderQueue.QueueName);
        string messageId = outboxId.ToString();
        while (true)
        {
            ServiceBusReceivedMessage? message = await receiver.ReceiveMessageAsync(TimeSpan.FromSeconds(10), Ct);
            Assert.NotNull(message);
            await receiver.CompleteMessageAsync(message, Ct);
            if (message.MessageId == messageId)
            {
                return message;
            }
        }
    }

    private static async Task<ServiceBusReceivedMessage> PeekAsync(ServiceBusClient client, long outboxId)
    {
        await using ServiceBusReceiver receiver = client.CreateReceiver(ServiceBusOrderQueue.QueueName);
        IReadOnlyList<ServiceBusReceivedMessage> messages = await receiver.PeekMessagesAsync(100, cancellationToken: Ct);
        string messageId = outboxId.ToString();
        return Assert.Single(messages, message => message.MessageId == messageId);
    }
}
