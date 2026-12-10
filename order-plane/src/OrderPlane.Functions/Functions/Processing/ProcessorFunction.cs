using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Core.Recovery;
using OrderPlane.Functions.Models.Queues;

namespace OrderPlane.Functions.Functions.Processing;

/// <summary>
/// Takes an order's message off the queue and settles it itself, last (ADR-0003 §6, ADR-0026).
/// </summary>
public sealed class ProcessorFunction(ProcessingService processingService, HealthCheckService healthCheckService, ILogger<ProcessorFunction> logger)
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
        ProcessingRequest? request = Read(message.Body);
        if (request is null)
        {
            logger.LogWarning("Message {MessageId} can't be read; dead-lettered.", message.MessageId);
            await actions.DeadLetterMessageAsync(message, deadLetterReason: UnreadableReason, deadLetterErrorDescription: "The body isn't an order message.", cancellationToken: cancellationToken);
            return;
        }

        Settlement settlement = await SettleAsync(request, cancellationToken);
        if (settlement != Settlement.Complete)
        {
            return;
        }

        await actions.CompleteMessageAsync(message, cancellationToken);
        await processingService.SweepLeftoversAsync(cancellationToken);
    }

    /// <summary>
    /// A health check tests a POS store, not its order, so it has its own service (M2 design).
    /// </summary>
    private async Task<Settlement> SettleAsync(ProcessingRequest request, CancellationToken cancellationToken)
    {
        if (request.ProcessingType == ProcessingType.HealthCheck)
        {
            return await healthCheckService.CheckAsync(request, cancellationToken);
        }

        return await processingService.ProcessAsync(request, cancellationToken);
    }

    /// <summary>
    /// Redelivering an unreadable body can't help, so it goes straight to the dead-letter queue (M1.11a design).
    /// </summary>
    public static ProcessingRequest? Read(BinaryData messageBody)
    {
        OrderMessageDto? body;
        try
        {
            body = messageBody.ToObjectFromJson<OrderMessageDto>();
        }
        catch (JsonException)
        {
            return null;
        }

        if (body is null || string.IsNullOrEmpty(body.Platform) || string.IsNullOrEmpty(body.PlatformOrderId))
        {
            return null;
        }

        ProcessingType? processingType = ReadType(body.ProcessingType);
        if (processingType is null)
        {
            return null;
        }

        return new ProcessingRequest(body.Platform, body.PlatformOrderId, body.PlatformShortOrderNumber, processingType.Value);
    }

    /// <summary>
    /// The type is resent with a reschedule, so a message without a known one can't be processed (M1.12b design).
    /// </summary>
    private static ProcessingType? ReadType(string? code)
    {
        if (string.IsNullOrEmpty(code))
        {
            return null;
        }

        try
        {
            return CodeConverter<ProcessingType>.FromCode(code);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
