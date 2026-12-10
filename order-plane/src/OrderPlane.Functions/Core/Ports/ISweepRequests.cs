namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// Asks for a sweep of the outbox a little later, after a send failed (ADR-0003 §5).
/// </summary>
public interface ISweepRequests
{
    Task RequestSweepAsync(CancellationToken cancellationToken);
}
