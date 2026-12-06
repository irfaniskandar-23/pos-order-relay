using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Xunit;

[assembly: AssemblyFixture(typeof(RunningSystem))]

// The whole system, started once by Aspire for every scenario test, with every app healthy.
public sealed class RunningSystem : IAsyncLifetime
{
    // The Grab simulator's OAuth secret for this run. The AppHost gives the order plane only its hash.
    public string SimulatorSecret { get; } = Guid.NewGuid().ToString("N");

    public DistributedApplication App { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        IDistributedApplicationTestingBuilder appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(
            [$"--Simulator:ClientSecret={SimulatorSecret}"], ct);
        App = await appHost.BuildAsync(ct);
        await App.StartAsync(ct);

        foreach (string name in new[] { "service-bus", "order-plane", "ops-portal", "mock-pos" })
        {
            await App.ResourceNotifications.WaitForResourceHealthyAsync(name, ct);
        }
    }

    public async ValueTask DisposeAsync() => await App.DisposeAsync();
}
