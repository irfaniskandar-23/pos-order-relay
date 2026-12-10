using Azure.Identity;
using Azure.Storage.Queues;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrderPlane.Functions.Adapters.Queues;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.Functions.Core.Recovery;

namespace Microsoft.Extensions.Hosting;

public static class RecoveryExtensions
{
    private const string HostStorageSetting = "AzureWebJobsStorage";
    private const string HostStorageAccountSetting = "AzureWebJobsStorage:accountName";
    private const string IdentityClientIdSetting = "Identity:ClientId";

    /// <summary>
    /// The outbox sweep, its request queue, and the daily run with its alert (ADR-0003 §5, §9, §10).
    /// </summary>
    public static IHostApplicationBuilder AddRecovery(this IHostApplicationBuilder builder)
    {
        builder.Services.AddValidatedOptions<SweepOptions>(SweepOptions.SectionName);

        QueueClient sweepQueue = CreateSweepQueue(builder.Configuration);
        builder.Services.AddSingleton(sweepQueue);
        builder.Services.AddSingleton<ISweepRequests, StorageSweepRequests>();
        builder.Services.AddScoped<SweepService>();

        builder.Services.AddValidatedOptions<DailyOptions>(DailyOptions.SectionName);
        builder.Services.AddSingleton<IAlerts, ServiceBusAlerts>();
        builder.Services.AddScoped<DailyService>();

        return builder;
    }

    /// <summary>
    /// The trigger's own connection: a connection string locally, the app's identity in Azure. Base64, as the trigger expects.
    /// <see href="https://learn.microsoft.com/azure/azure-functions/functions-reference#connecting-to-host-storage-with-an-identity"/>
    /// </summary>
    private static QueueClient CreateSweepQueue(IConfiguration configuration)
    {
        QueueClientOptions options = new()
        {
            MessageEncoding = QueueMessageEncoding.Base64,
        };

        string? connectionString = configuration[HostStorageSetting];
        if (!string.IsNullOrEmpty(connectionString))
        {
            return new QueueClient(connectionString, StorageSweepRequests.QueueName, options);
        }

        string? accountName = configuration[HostStorageAccountSetting];
        string? clientId = configuration[IdentityClientIdSetting];
        if (string.IsNullOrEmpty(accountName) || string.IsNullOrEmpty(clientId))
        {
            throw new InvalidOperationException("The Functions host storage isn't configured: set AzureWebJobsStorage, or its account name and the app's identity.");
        }

        Uri queueUri = new($"https://{accountName}.queue.core.windows.net/{StorageSweepRequests.QueueName}");
        var identity = ManagedIdentityId.FromUserAssignedClientId(clientId);
        ManagedIdentityCredential credential = new(identity);
        return new QueueClient(queueUri, credential, options);
    }
}
