using System.Reflection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Microsoft.Extensions.Hosting;

/// <summary>
/// What every app answers on <c>/alive</c> (ADR-0025 §7). The version carries the commit, so a deploy can see its own build.
/// </summary>
public sealed record AliveResponse(
    string Status,

    string Version
)
{
    private const string UnknownVersion = "unknown";

    private static readonly string _thisBuild = ReadThisBuild();

    public static AliveResponse For(HealthStatus status)
    {
        return new AliveResponse(status.ToString(), _thisBuild);
    }

    private static string ReadThisBuild()
    {
        var entryAssembly = Assembly.GetEntryAssembly();
        if (entryAssembly is null)
        {
            return UnknownVersion;
        }

        AssemblyInformationalVersionAttribute? version = entryAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        if (version is null)
        {
            return UnknownVersion;
        }

        return version.InformationalVersion;
    }
}
