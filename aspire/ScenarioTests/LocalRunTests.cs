using System.Net.Http.Json;
using System.Reflection;
using Aspire.Hosting;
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

        foreach (string name in new[] { "service-bus", "order-plane", "ops-portal", "mock-pos" })
        {
            await app.ResourceNotifications.WaitForResourceHealthyAsync(name, ct);
        }

        // Each app's alive check answers with the build it runs: the same build as this test,
        // since one build compiles them all (ADR-0025 §7).
        string thisBuild = typeof(LocalRunTests).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        foreach (string name in new[] { "order-plane", "ops-portal", "mock-pos" })
        {
            using HttpClient http = app.CreateHttpClient(name);
            AliveAnswer? alive = await http.GetFromJsonAsync<AliveAnswer>("/alive", ct);
            Assert.Equal(new AliveAnswer("Healthy", thisBuild), alive);
        }

        string? connectionString = await app.GetConnectionStringAsync("service-bus", ct);
        await using var client = new ServiceBusClient(connectionString);
        await client.CreateSender("orders").SendMessageAsync(new ServiceBusMessage("hello"), ct);
        ServiceBusReceivedMessage received = await client.CreateReceiver("orders").ReceiveMessageAsync(TimeSpan.FromSeconds(30), ct);

        Assert.Equal("hello", received?.Body.ToString());
    }
}

// What /alive answers. The test reads it as an outside caller would, so it doesn't reuse the apps' type.
internal sealed record AliveAnswer(string Status, string Version);
