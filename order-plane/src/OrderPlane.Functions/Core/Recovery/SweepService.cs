using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Ports;

namespace OrderPlane.Functions.Core.Recovery;

/// <summary>
/// Sends every outbox row its writer left unsent (ADR-0003 §5, M2 design).
/// </summary>
public sealed class SweepService(
    IOutboxSender sender,
    IOptions<SweepOptions> options,
    TimeProvider time,
    ILogger<SweepService> logger)
{
    /// <summary>
    /// Throws when a row is still unsent; it never posts a new request (ADR-0003 §5).
    /// </summary>
    public async Task SweepAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset createdBefore = time.GetUtcNow() - options.Value.MinimumAge;
        bool allSent = await sender.SendAllUnsentAsync(createdBefore, cancellationToken);
        if (!allSent)
        {
            throw new SweepFailedException("The sweep left outbox rows unsent.");
        }

        logger.LogInformation("The sweep sent every outbox row written before {CreatedBefore}.", createdBefore);
    }
}
