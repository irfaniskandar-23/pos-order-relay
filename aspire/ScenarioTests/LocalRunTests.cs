using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Azure.Messaging.ServiceBus;
using Xunit;

public class LocalRunTests
{
    // 10 minutes: a first run downloads about 3 GB of images (M0.2 spec).
    [Fact(Timeout = 600_000)]
    public async Task The_system_starts_and_a_message_goes_through_the_orders_queue()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        IDistributedApplicationTestingBuilder appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(ct);
        await using DistributedApplication app = await appHost.BuildAsync(ct);
        await app.StartAsync(ct);

        foreach (string name in new[] { "service-bus", "ops-portal", "mock-pos" })
        {
            await app.ResourceNotifications.WaitForResourceHealthyAsync(name, ct);
        }
        // The Function App has no health check until /health/ready, so running is the most it can show.
        await app.ResourceNotifications.WaitForResourceAsync("order-plane", KnownResourceStates.Running, ct);

        string? connectionString = await app.GetConnectionStringAsync("service-bus", ct);
        await using var client = new ServiceBusClient(connectionString);
        await client.CreateSender("orders").SendMessageAsync(new ServiceBusMessage("hello"), ct);
        ServiceBusReceivedMessage received = await client.CreateReceiver("orders").ReceiveMessageAsync(TimeSpan.FromSeconds(30), ct);

        Assert.Equal("hello", received?.Body.ToString());
    }
}
