using Microsoft.Extensions.Configuration;

namespace Aspire.Hosting;

public static class LocalPosExtensions
{
    /// <summary>
    /// Gives the mock POS the local POS key, and odds where only forced failures fail (M1.9 design).
    /// </summary>
    public static IResourceBuilder<T> WithLocalPos<T>(
        this IResourceBuilder<T> mockPos,
        IConfiguration configuration)
        where T : IResourceWithEnvironment
    {
        string customerId = configuration["LocalPosKey:CustomerId"]!;
        string key = configuration["LocalPosKey:Key"]!;

        mockPos.WithEnvironment($"PosKeys__{customerId}", key);
        mockPos.WithEnvironment("MockPos__Odds__Success", "100");
        mockPos.WithEnvironment("MockPos__Odds__Error", "0");
        mockPos.WithEnvironment("MockPos__Odds__Timeout", "0");
        mockPos.WithEnvironment("MockPos__TimeoutDelay", "00:00:05");

        return mockPos;
    }

    /// <summary>
    /// Gives the order plane the same POS key, and a POS timeout shorter than the mock's forced delay (M1.11a design).
    /// </summary>
    public static IResourceBuilder<T> WithLocalPosKey<T>(
        this IResourceBuilder<T> orderPlane,
        IConfiguration configuration)
        where T : IResourceWithEnvironment
    {
        string customerId = configuration["LocalPosKey:CustomerId"]!;
        string key = configuration["LocalPosKey:Key"]!;

        orderPlane.WithEnvironment($"PosKeys__{customerId}", key);
        orderPlane.WithEnvironment("Processor__PosCallTimeout", "00:00:03");
        orderPlane.WithEnvironment("Processor__Lease", "00:00:12");

        return orderPlane;
    }
}