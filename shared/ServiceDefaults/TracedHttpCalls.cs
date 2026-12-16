namespace Microsoft.Extensions.Hosting;

/// <summary>Which outgoing HTTP calls become spans: the app's own, never its plumbing.</summary>
public static class TracedHttpCalls
{
    private const string SentryHostSuffix = ".sentry.io";
    private const string SettlementPath = "/Settlement/";
    private const string ManagedIdentityTokenPath = "/msi/token";

    /// <summary>
    /// Sentry's uploads, managed identity token fetches, and the Functions worker settling a message with its host aren't traced.
    /// <see href="https://learn.microsoft.com/azure/azure-functions/functions-bindings-service-bus-trigger#usage"/>
    /// </summary>
    public static bool IsTraced(HttpRequestMessage request)
    {
        Uri? address = request.RequestUri;
        if (address is null)
        {
            return true;
        }

        if (address.Host.EndsWith(SentryHostSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (address.AbsolutePath.StartsWith(ManagedIdentityTokenPath, StringComparison.Ordinal))
        {
            return false;
        }

        bool settlesWithHost = address.IsLoopback && address.AbsolutePath.StartsWith(SettlementPath, StringComparison.Ordinal);
        return !settlesWithHost;
    }
}
