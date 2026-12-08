using Aspire.Azure.Messaging.ServiceBus;
using Azure.Core.Extensions;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Azure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrderPlane.Functions.Adapters.Queues;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Ports;

namespace Microsoft.Extensions.Hosting;

public static class OrderQueueExtensions
{
    private const string ConnectionName = "service-bus";
    private const string IdentityClientIdSetting = "Identity:ClientId";

    /// <summary>
    /// The orders queue on Service Bus, signed in with the app's identity in Azure (ADR-0003 §2).
    /// <see href="https://aspire.dev/integrations/cloud/azure/azure-service-bus/azure-service-bus-connect/"/>
    /// </summary>
    public static IHostApplicationBuilder AddOrderQueue(this IHostApplicationBuilder builder)
    {
        string? clientId = builder.Configuration[IdentityClientIdSetting];
        ServiceBusSendOptions send = ReadSendOptions(builder.Configuration);

        builder.AddAzureServiceBusClient(
            ConnectionName,
            settings => UseAppIdentity(settings, clientId),
            clientBuilder => clientBuilder.ConfigureOptions(options => UseSendRetries(options, send)));

        builder.Services.AddSingleton<IOrderQueue, ServiceBusOrderQueue>();
        return builder;
    }

    /// <summary>
    /// The emulator's connection string carries its own key, and then overrides this credential.
    /// </summary>
    private static void UseAppIdentity(AzureMessagingServiceBusSettings settings, string? clientId)
    {
        if (string.IsNullOrEmpty(clientId))
        {
            return;
        }

        var identity = ManagedIdentityId.FromUserAssignedClientId(clientId);
        settings.Credential = new ManagedIdentityCredential(identity);
    }

    private static void UseSendRetries(ServiceBusClientOptions options, ServiceBusSendOptions send)
    {
        options.RetryOptions.Mode = ServiceBusRetryMode.Exponential;
        options.RetryOptions.TryTimeout = send.TryTimeout;
        options.RetryOptions.MaxRetries = send.MaxRetries;
        options.RetryOptions.Delay = send.Delay;
        options.RetryOptions.MaxDelay = send.MaxDelay;
    }

    private static ServiceBusSendOptions ReadSendOptions(IConfiguration configuration)
    {
        ServiceBusSendOptions? configured = configuration.GetSection(ServiceBusSendOptions.SectionName).Get<ServiceBusSendOptions>();
        if (configured is null)
        {
            return new ServiceBusSendOptions();
        }

        return configured;
    }
}
