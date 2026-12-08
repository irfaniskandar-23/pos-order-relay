namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// Sends an order's outbox rows after the commit that wrote them (ADR-0003 §5).
/// </summary>
public interface IOutboxSender
{
    /// <summary>
    /// Never throws for a failed send: the order is already saved (ADR-0003 §2).
    /// </summary>
    Task SendUnsentAsync(string platform, string platformOrderId, CancellationToken cancellationToken);
}
