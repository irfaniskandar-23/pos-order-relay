using Microsoft.Extensions.Configuration;

namespace Aspire.Hosting;

public static class LocalPosExtensions
{
    private const string ScenarioKeysSection = "ScenarioPosKeys";

    private const string DemoKeysSection = "DemoPosKeys";

    private const string CommentKey = "Comment";

    /// <summary>
    /// Gives the mock POS the local POS keys, the switch key, and odds where only forced failures fail (M1.9, M2 designs).
    /// </summary>
    public static IResourceBuilder<T> WithLocalPos<T>(
        this IResourceBuilder<T> mockPos,
        IConfiguration configuration)
        where T : IResourceWithEnvironment
    {
        string customerId = configuration["LocalPosKey:CustomerId"]!;
        string key = configuration["LocalPosKey:Key"]!;

        mockPos.WithEnvironment($"PosKeys__{customerId}", key);
        AddKeys(mockPos, configuration.GetSection(ScenarioKeysSection));
        AddKeys(mockPos, configuration.GetSection(DemoKeysSection));
        mockPos.WithEnvironment("MockPos__SwitchKey", configuration["LocalSwitchKey:Key"]!);
        mockPos.WithEnvironment("MockPos__Odds__Success", "100");
        mockPos.WithEnvironment("MockPos__Odds__Error", "0");
        mockPos.WithEnvironment("MockPos__Odds__Timeout", "0");
        mockPos.WithEnvironment("MockPos__TimeoutDelay", "00:00:05");

        return mockPos;
    }

    /// <summary>
    /// Gives the order plane the same POS keys, and numbers short enough for a test to watch (M1.11a, M2 designs).
    /// </summary>
    public static IResourceBuilder<T> WithLocalPosKey<T>(
        this IResourceBuilder<T> orderPlane,
        IConfiguration configuration)
        where T : IResourceWithEnvironment
    {
        string customerId = configuration["LocalPosKey:CustomerId"]!;
        string key = configuration["LocalPosKey:Key"]!;

        orderPlane.WithEnvironment($"PosKeys__{customerId}", key);
        AddKeys(orderPlane, configuration.GetSection(ScenarioKeysSection));
        AddKeys(orderPlane, configuration.GetSection(DemoKeysSection));
        orderPlane.WithEnvironment("Processor__PosCallTimeout", "00:00:03");
        orderPlane.WithEnvironment("Processor__Lease", "00:00:12");
        orderPlane.WithEnvironment("Processor__AttemptLimit", "3");
        orderPlane.WithEnvironment("Processor__FirstRetryDelay", "00:00:02");
        orderPlane.WithEnvironment("Processor__MaxRetryDelay", "00:00:05");
        orderPlane.WithEnvironment("Processor__HealthCheckInterval", "00:00:03");
        orderPlane.WithEnvironment("Processor__MaxHealthCheckInterval", "00:00:10");
        orderPlane.WithEnvironment("Sweep__MinimumAge", "00:00:02");

        return orderPlane;
    }

    private static void AddKeys<T>(IResourceBuilder<T> resource, IConfigurationSection keys)
        where T : IResourceWithEnvironment
    {
        foreach (IConfigurationSection customer in keys.GetChildren())
        {
            if (customer.Key == CommentKey)
            {
                continue;
            }

            resource.WithEnvironment($"PosKeys__{customer.Key}", customer.Value!);
        }
    }
}