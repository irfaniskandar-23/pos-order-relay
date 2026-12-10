using Microsoft.Azure.Functions.Worker;
using OrderPlane.Functions.Adapters.Queues;
using OrderPlane.Functions.Core.Recovery;

namespace OrderPlane.Functions.Functions.Recovery;

/// <summary>
/// Sweeps the outbox when a send failed; a throw lets the runtime retry, then park, the request (ADR-0003 §5).
/// <see href="https://learn.microsoft.com/azure/azure-functions/functions-bindings-storage-queue-trigger#poison-messages"/>
/// </summary>
public sealed class SweepFunction(SweepService sweepService)
{
    public const string Name = "SweepFunction";

    [Function(Name)]
    public async Task Run(
        [QueueTrigger(StorageSweepRequests.QueueName)] string request,
        CancellationToken cancellationToken)
    {
        await sweepService.SweepAsync(cancellationToken);
    }
}
