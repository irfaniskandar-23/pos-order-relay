namespace Microsoft.Extensions.Hosting;

/// <summary>Whether the app traces the requests it receives, or leaves that to the function's own span.</summary>
public enum IncomingRequests
{
    TracedHere,

    NotTraced,
}
