using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;
using Microsoft.Extensions.Options;
using OrderPlane.Functions.Adapters.Queues;
using OrderPlane.Functions.Config;
using Testcontainers.Azurite;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// A sweep request lands on its queue, hidden for the delay, encoded as the trigger expects (ADR-0003 §5).
/// <see href="https://dotnet.testcontainers.org/modules/azurite/"/>
/// </summary>
public sealed class SweepRequestsTests : IAsyncLifetime
{
    private const string Image = "mcr.microsoft.com/azure-storage/azurite:latest";

    /// <summary>
    /// The SDK can be newer than Azurite; Aspire's local Azurite skips the check the same way.
    /// </summary>
    private const string SkipApiVersionCheck = "--skipApiVersionCheck";

    private readonly AzuriteContainer _azurite = new AzuriteBuilder(Image)
        .WithCommand(SkipApiVersionCheck)
        .Build();

    public async ValueTask InitializeAsync()
    {
        await _azurite.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _azurite.DisposeAsync();
    }

    [Fact]
    public async Task A_request_is_queued_but_hidden_for_the_delay()
    {
        QueueClient queue = Queue();
        StorageSweepRequests requests = new(queue, Delay(TimeSpan.FromMinutes(1)));

        await requests.RequestSweepAsync(Ct);

        QueueProperties properties = await queue.GetPropertiesAsync(Ct);
        PeekedMessage[] visible = await queue.PeekMessagesAsync(32, Ct);
        Assert.Equal(1, properties.ApproximateMessagesCount);
        Assert.Empty(visible);
    }

    [Fact]
    public async Task A_request_is_base64_as_the_trigger_reads_it()
    {
        QueueClient queue = Queue();
        StorageSweepRequests requests = new(queue, Delay(TimeSpan.Zero));

        await requests.RequestSweepAsync(Ct);

        QueueClient raw = new(_azurite.GetConnectionString(), StorageSweepRequests.QueueName);
        PeekedMessage[] peeked = await raw.PeekMessagesAsync(32, Ct);
        PeekedMessage message = Assert.Single(peeked);
        Assert.Equal(Convert.ToBase64String("sweep"u8), message.Body.ToString());
    }

    /// <summary>
    /// A fresh container per test, so each starts with the queue missing.
    /// </summary>
    private QueueClient Queue()
    {
        QueueClientOptions options = new()
        {
            MessageEncoding = QueueMessageEncoding.Base64,
        };
        return new QueueClient(_azurite.GetConnectionString(), StorageSweepRequests.QueueName, options);
    }

    private static IOptions<SweepOptions> Delay(TimeSpan delay)
    {
        SweepOptions options = new()
        {
            RequestDelay = delay,
        };
        return Options.Create(options);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
