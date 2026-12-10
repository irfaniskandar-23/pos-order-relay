using System.Globalization;
using System.Text.Json;
using Azure.Messaging.ServiceBus;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.Functions.Core.Recovery;
using OrderPlane.Functions.Models.Queues;

namespace OrderPlane.Functions.Adapters.Queues;

/// <summary>
/// Raises the daily check's alert: a free metric alert fires on the queue's active messages (ADR-0003 §10).
/// </summary>
public sealed class ServiceBusAlerts(ServiceBusClient client) : IAlerts, IAsyncDisposable
{
    public const string QueueName = "daily-check-alerts";

    private const string JsonContentType = "application/json";

    private const string DayFormat = "yyyy-MM-dd";

    private readonly ServiceBusSender _sender = client.CreateSender(QueueName);

    public async Task RaiseDailyCheckAsync(DailyCheckFindings findings, CancellationToken cancellationToken)
    {
        List<StoreFailureRateDto> stores = [];
        foreach (StoreFailureRate store in findings.StoresAboveThreshold)
        {
            stores.Add(new StoreFailureRateDto(store.Platform, store.PlatformStoreId, store.Received, store.Failed));
        }

        string day = findings.Day.ToString(DayFormat, CultureInfo.InvariantCulture);
        DailyCheckAlertDto body = new(day, findings.StuckCount, stores);
        ServiceBusMessage message = new(JsonSerializer.Serialize(body))
        {
            ContentType = JsonContentType,
        };

        await _sender.SendMessageAsync(message, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _sender.DisposeAsync();
    }
}
