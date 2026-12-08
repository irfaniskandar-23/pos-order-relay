using System.Net.Http.Json;
using System.Reflection;
using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Azure.Messaging.ServiceBus;
using Xunit;

public class LocalRunTests(RunningSystem system)
{
    [Fact]
    public async Task The_system_starts_and_a_message_goes_through_the_orders_queue()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;

        string thisBuild = ReadThisBuild();
        foreach (string name in new[] { "order-plane", "ops-portal", "mock-pos" })
        {
            using HttpClient http = system.App.CreateHttpClient(name);
            using HttpResponseMessage response = await http.GetAsync("/alive", ct);
            Replies.AssertJson(response);

            AliveResponseDto? alive = await response.Content.ReadFromJsonAsync<AliveResponseDto>(ct);
            Assert.Equal(new AliveResponseDto("Healthy", thisBuild), alive);
        }

        string messageId = Guid.NewGuid().ToString("N");
        ServiceBusMessage hello = new("hello")
        {
            MessageId = messageId,
        };
        await OrdersQueue.SendAsync(system.App, hello, ct);

        IReadOnlyList<ServiceBusReceivedMessage> found = await OrdersQueue.FindAsync(system.App, messageId, ct);
        ServiceBusReceivedMessage received = Assert.Single(found);
        Assert.Equal("hello", received.Body.ToString());
    }

    /// <summary>
    /// One build compiles every app, so each <c>/alive</c> must report this test's own build (ADR-0025 §7).
    /// </summary>
    private static string ReadThisBuild()
    {
        Assembly testAssembly = typeof(LocalRunTests).Assembly;
        AssemblyInformationalVersionAttribute version = testAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!;
        return version.InformationalVersion;
    }
}

/// <summary>
/// Read as an outside caller would, so the test doesn't reuse the apps' type.
/// </summary>
internal sealed record AliveResponseDto(
    string Status,

    string Version
);
