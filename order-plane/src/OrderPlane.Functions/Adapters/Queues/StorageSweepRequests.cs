using Azure.Storage.Queues;
using Microsoft.Extensions.Options;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Ports;

namespace OrderPlane.Functions.Adapters.Queues;

/// <summary>
/// Sweep requests on the Functions host's own storage queue, hidden until the queue has had time to recover (ADR-0003 §5).
/// </summary>
public sealed class StorageSweepRequests(QueueClient queue, IOptions<SweepOptions> options) : ISweepRequests
{
    public const string QueueName = "sweep-requests";

    /// <summary>
    /// The sweep needs no details: it sends every unsent row.
    /// </summary>
    private const string RequestBody = "sweep";

    /// <summary>
    /// Requests are rare, so checking for the queue each time costs nothing that matters.
    /// <see href="https://learn.microsoft.com/dotnet/api/azure.storage.queues.queueclient.sendmessageasync"/>
    /// </summary>
    public async Task RequestSweepAsync(CancellationToken cancellationToken)
    {
        await queue.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
        await queue.SendMessageAsync(RequestBody, options.Value.RequestDelay, null, cancellationToken);
    }
}
