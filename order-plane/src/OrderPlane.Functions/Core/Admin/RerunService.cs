using Microsoft.Extensions.Logging;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Ports;

namespace OrderPlane.Functions.Core.Admin;

/// <summary>
/// Re-runs <c>FAILED</c> and <c>REJECTED</c> orders from their stored payload, through the outbox (ADR-0003 §9, ADR-0014 §4).
/// </summary>
public sealed class RerunService(
    IRerunRepository repository,
    IUnitOfWork unitOfWork,
    IOutboxRepository outbox,
    IOutboxSender sender,
    TimeProvider time,
    ILogger<RerunService> logger)
{
    /// <summary>
    /// Each order in its own transaction, so one failure never undoes another's re-run. A repeated order runs once.
    /// </summary>
    public async Task<IReadOnlyList<RerunResult>> RerunAsync(IReadOnlyList<RerunTarget> targets, CancellationToken cancellationToken)
    {
        List<RerunResult> results = [];
        foreach (RerunTarget target in targets.Distinct())
        {
            RerunResult result = await RerunOneAsync(target, cancellationToken);
            results.Add(result);
        }

        return results;
    }

    private async Task<RerunResult> RerunOneAsync(RerunTarget target, CancellationToken cancellationToken)
    {
        DateTimeOffset now = time.GetUtcNow();
        RerunOrder? queued = null;

        async Task QueueOnceAsync(CancellationToken attemptToken)
        {
            queued = await repository.QueueForRerunAsync(target, now, attemptToken);
            if (queued is null)
            {
                return;
            }

            OrderMessage rerun = new(target.Platform, target.PlatformOrderId, queued.PlatformShortOrderNumber, ProcessingType.Rerun);
            await outbox.AddAsync(queued.OrderId, rerun, null, attemptToken);
        }

        await unitOfWork.RunInTransactionAsync(QueueOnceAsync, cancellationToken);

        if (queued is null)
        {
            string reason = await SkipReasonAsync(target, cancellationToken);
            logger.LogInformation("Re-run of {Platform}:{PlatformOrderId} skipped: {Reason}", target.Platform, target.PlatformOrderId, reason);
            return new RerunResult(target, false, null, reason);
        }

        await sender.SendUnsentAsync(target.Platform, target.PlatformOrderId, cancellationToken);
        logger.LogInformation("Re-run {RerunNumber} of {Platform}:{PlatformOrderId} queued", queued.RerunCount, target.Platform, target.PlatformOrderId);
        return new RerunResult(target, true, queued.RerunCount, null);
    }

    /// <summary>
    /// Stuck and <c>REQUIRE_SETUP</c> orders land here too, because their status is never <c>FAILED</c> or <c>REJECTED</c> (PRD RUN-4).
    /// </summary>
    private async Task<string> SkipReasonAsync(RerunTarget target, CancellationToken cancellationToken)
    {
        string? status = await repository.FindStatusAsync(target, cancellationToken);
        if (status is null)
        {
            return "No order has this ID.";
        }

        return $"The order is {status}, not FAILED or REJECTED.";
    }
}
