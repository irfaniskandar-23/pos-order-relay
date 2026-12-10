namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// Sends an order's outbox rows after the commit that wrote them (ADR-0003 §5).
/// </summary>
public interface IOutboxSender
{
    /// <summary>
    /// <c>true</c> when every unsent row went out. Never throws for a failed send (ADR-0003 §2).
    /// </summary>
    Task<bool> SendUnsentAsync(string platform, string platformOrderId, CancellationToken cancellationToken);

    /// <summary>
    /// The sweep's send: every unsent row written before the cut-off. Never posts a sweep request.
    /// </summary>
    Task<bool> SendAllUnsentAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken);
}
