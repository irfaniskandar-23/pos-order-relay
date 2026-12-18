using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

[assembly: AssemblyFixture(typeof(RunningSystem))]

/// <summary>
/// The whole system, started once and shared by every scenario test, because a start takes about 90 seconds.
/// </summary>
public sealed class RunningSystem : IAsyncLifetime
{
    public DistributedApplication App { get; private set; } = null!;

    public string ClientId { get; private set; } = "";

    public string ClientSecret { get; private set; } = "";

    public string PosKey { get; private set; } = "";

    public string SwitchKey { get; private set; } = "";

    public string AdminKey { get; private set; } = "";

    public string AdminAudience { get; private set; } = "";

    private readonly Dictionary<int, string> _posKeys = [];

    /// <summary>
    /// Allows 10 minutes, because a first run downloads about 3 GB of images.
    /// </summary>
    public async ValueTask InitializeAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        CancellationToken ct = timeout.Token;

        IDistributedApplicationTestingBuilder appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(ct);
        ClientId = appHost.Configuration["LocalOAuthClient:ClientId"]!;
        ClientSecret = appHost.Configuration["LocalOAuthClient:Secret"]!;
        PosKey = appHost.Configuration["LocalPosKey:Key"]!;
        SwitchKey = appHost.Configuration["LocalSwitchKey:Key"]!;
        AdminKey = appHost.Configuration["LocalAdminKey:Key"]!;
        AdminAudience = appHost.Configuration["LocalAdminKey:Audience"]!;
        _posKeys[TestStores.DemoCustomer] = PosKey;
        foreach (IConfigurationSection customer in appHost.Configuration.GetSection("ScenarioPosKeys").GetChildren())
        {
            if (int.TryParse(customer.Key, out int customerId))
            {
                _posKeys[customerId] = customer.Value!;
            }
        }

        App = await appHost.BuildAsync(ct);
        await App.StartAsync(ct);
        foreach (string name in new[] { "servicebus", "order-plane", "ops-portal", "mock-pos" })
        {
            await App.ResourceNotifications.WaitForResourceHealthyAsync(name, ct);
        }
    }

    public string PosKeyOf(int customerId)
    {
        return _posKeys[customerId];
    }

    public async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
    }
}
