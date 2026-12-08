using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace OrderPlane.UnitTests.Queues;

/// <summary>
/// In Azure the sender finds its namespace in Aspire's own setting, leaving the trigger's connection unambiguous (M1.11b design).
/// </summary>
public sealed class OrderQueueSetupTests
{
    private const string NamespaceSetting = "Aspire:Azure:Messaging:ServiceBus:servicebus:FullyQualifiedNamespace";
    private const string Namespace = "relay-test.servicebus.windows.net";

    [Fact]
    public void The_sender_finds_its_namespace_in_aspires_setting()
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Configuration[NamespaceSetting] = Namespace;
        builder.Configuration["Identity:ClientId"] = "00000000-0000-0000-0000-000000000001";
        builder.AddOrderQueue();
        using IHost host = builder.Build();

        ServiceBusClient client = host.Services.GetRequiredService<ServiceBusClient>();

        Assert.Equal(Namespace, client.FullyQualifiedNamespace);
    }
}
