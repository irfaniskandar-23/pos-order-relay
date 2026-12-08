using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Models.Queues;

namespace OrderPlane.Functions.Functions.Processing;

/// <summary>
/// Takes an order's message off the queue and settles it itself, last (ADR-0003 §6, ADR-0026).
/// </summary>
public sealed class ProcessorFunction(ProcessingService processingService, ILogger<ProcessorFunction> logger)
{
    /// <summary>
    /// No hyphen, so <c>AzureWebJobs.ProcessorFunction.Disabled</c> can switch it off in Azure.
    /// <see href="https://learn.microsoft.com/azure/azure-functions/disable-function"/>
    /// </summary>
    public const string Name = "ProcessorFunction";

    private const string QueueName = "orders";
    private const string ConnectionName = "servicebus";
    private const string UnreadableReason = "UnreadableMessage";

    [Function(Name)]
    public async Task Run(
        [ServiceBusTrigger(QueueName, Connection = ConnectionName, AutoCompleteMessages = false)] ServiceBusReceivedMessage message,
        ServiceBusMessageActions actions,
        CancellationToken cancellationToken)
    {
        ProcessingRequest? request = Read(message);
        if (request is null)
        {
            logger.LogWarning("Message {MessageId} can't be read; dead-lettered.", message.MessageId);
            await actions.DeadLetterMessageAsync(message, deadLetterReason: UnreadableReason, deadLetterErrorDescription: "The body isn't an order message.", cancellationToken: cancellationToken);
            return;
        }

        Settlement settlement = await processingService.ProcessAsync(request, cancellationToken);
        if (settlement == Settlement.Complete)
        {
            await actions.CompleteMessageAsync(message, cancellationToken);
        }
    }

    /// <summary>
    /// Redelivering an unreadable body can't help, so it goes straight to the dead-letter queue (M1.11a design).
    /// </summary>
    private static ProcessingRequest? Read(ServiceBusReceivedMessage message)
    {
        OrderMessageDto? body;
        try
        {
            body = message.Body.ToObjectFromJson<OrderMessageDto>();
        }
        catch (JsonException)
        {
            return null;
        }

        if (body is null || string.IsNullOrEmpty(body.Platform) || string.IsNullOrEmpty(body.PlatformOrderId))
        {
            return null;
        }

        return new ProcessingRequest(body.Platform, body.PlatformOrderId);
    }
}
