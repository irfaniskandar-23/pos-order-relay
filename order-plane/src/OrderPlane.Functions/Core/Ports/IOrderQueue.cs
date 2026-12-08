using OrderPlane.Functions.Core.Outbox;

namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// The orders queue, which only sends (ADR-0026 §1).
/// </summary>
public interface IOrderQueue
{
    /// <summary>
    /// Sends the message now, or holds it until its scheduled time when that's still ahead.
    /// </summary>
    Task SendAsync(PendingMessage message, CancellationToken cancellationToken);
}
