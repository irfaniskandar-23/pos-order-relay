using Testcontainers.MsSql;
using Testcontainers.ServiceBus;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// The Service Bus emulator with an <c>orders</c> queue, on the tests' own SQL Server to save memory.
/// <see href="https://dotnet.testcontainers.org/modules/servicebus/"/>
/// </summary>
public sealed class OrderQueueEmulator(RelayDatabase database) : IAsyncLifetime
{
    private const string Image = "mcr.microsoft.com/azure-messaging/servicebus-emulator:latest";
    private const string ConfigFile = "service-bus-emulator.json";

    private ServiceBusContainer? _container;

    public string ConnectionString { get; private set; } = "";

    public async ValueTask InitializeAsync()
    {
        _container = new ServiceBusBuilder(Image)
            .WithAcceptLicenseAgreement(true)
            .WithMsSqlContainer(database.Network, database.Container, RelayDatabase.NetworkAlias, MsSqlBuilder.DefaultPassword)
            .WithConfig(ConfigFile)
            .Build();

        await _container.StartAsync();
        ConnectionString = _container.GetConnectionString();
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }
}
