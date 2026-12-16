namespace Microsoft.Extensions.Hosting;

/// <summary>Who traces the requests an app receives: the app itself, or a host that forwards them to it.</summary>
public enum IncomingRequests
{
    TracedHere,

    TracedByHost,
}
