using System.Reflection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Microsoft.Extensions.Hosting;

// What every app answers on /alive (ADR-0025 §7): that it's up, and which build it runs, for example
// "1.0.0+3f2a9c…". The .NET SDK adds the commit to the version (ADR-0025 §8), so after a deploy the
// workflow can tell that the new build is the one answering, not the old one.
// Both are public in this repository, so the answer gives nothing away.
public sealed record AliveResponse(string Status, string Version)
{
    private static readonly string _thisBuild = Assembly.GetEntryAssembly()?
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    public static AliveResponse For(HealthStatus status) => new(status.ToString(), _thisBuild);
}
