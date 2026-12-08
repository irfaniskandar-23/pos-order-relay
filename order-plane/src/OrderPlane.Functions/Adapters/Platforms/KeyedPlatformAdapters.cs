using Microsoft.Extensions.DependencyInjection;
using OrderPlane.Functions.Core.Ports;

namespace OrderPlane.Functions.Adapters.Platforms;

/// <summary>
/// Finds an adapter among the keyed singletons (ADR-0007).
/// <see href="https://learn.microsoft.com/dotnet/core/extensions/dependency-injection/overview#keyed-services"/>
/// </summary>
public sealed class KeyedPlatformAdapters(IServiceProvider services) : IPlatformAdapters
{
    public IPlatformAdapter? Find(string platform)
    {
        return services.GetKeyedService<IPlatformAdapter>(platform);
    }
}
