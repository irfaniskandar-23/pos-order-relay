using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Ports;

namespace OrderPlane.Functions.Core.Recovery;

/// <summary>
/// The daily run: sweep, release one parked order per store, then check, in one database wake (M2 design).
/// </summary>
public sealed class DailyService(
    IRecoveryRepository recovery,
    IUnitOfWork unitOfWork,
    IOutboxRepository outbox,
    IOutboxSender sender,
    IAlerts alerts,
    IOptions<DailyOptions> options,
    IOptions<SweepOptions> sweepOptions,
    TimeProvider time,
    ILogger<DailyService> logger)
{
    /// <summary>
    /// A failed sweep doesn't stop the release and the check; it throws at the end, so the run shows as failed.
    /// </summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = time.GetUtcNow();
        DateTimeOffset createdBefore = now - sweepOptions.Value.MinimumAge;
        bool swept = await sender.SendAllUnsentAsync(createdBefore, cancellationToken);

        await ReleaseOnePerStoreAsync(now, cancellationToken);
        await CheckAsync(now, cancellationToken);

        if (!swept)
        {
            throw new SweepFailedException("The daily sweep left outbox rows unsent.");
        }
    }

    private async Task ReleaseOnePerStoreAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        IReadOnlyList<ReleasedOrder> released = [];

        async Task ReleaseOnceAsync(CancellationToken attemptToken)
        {
            released = await recovery.ReleaseOnePerStoreAsync(now, attemptToken);
            foreach (ReleasedOrder order in released)
            {
                OrderMessage release = new(order.Platform, order.PlatformOrderId, order.PlatformShortOrderNumber, ProcessingType.SetupRelease);
                await outbox.AddAsync(order.OrderId, release, null, attemptToken);
            }
        }

        await unitOfWork.RunInTransactionAsync(ReleaseOnceAsync, cancellationToken);
        logger.LogInformation("The daily run released {Count} parked orders, one per store.", released.Count);

        foreach (ReleasedOrder order in released)
        {
            await sender.SendUnsentAsync(order.Platform, order.PlatformOrderId, cancellationToken);
        }
    }

    /// <summary>
    /// Alerts only when something is found; it stores nothing and re-runs nothing (ORD-6).
    /// </summary>
    private async Task CheckAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        DailyOptions daily = options.Value;
        DateOnly day = PreviousDay(now, daily.TimeZoneOffset);
        DateTimeOffset from = new(day.ToDateTime(TimeOnly.MinValue), daily.TimeZoneOffset);
        DateTimeOffset to = from.AddDays(1);

        int stuckCount = await recovery.CountStuckAsync(now, daily.QueuedStuckMargin, daily.RetryStuckMargin, cancellationToken);
        IReadOnlyList<StoreFailureRate> rates = await recovery.FailureRatesAsync(from, to, now, daily.QueuedStuckMargin, daily.RetryStuckMargin, cancellationToken);
        List<StoreFailureRate> aboveThreshold = AboveThreshold(rates, daily.FailureRateThreshold);

        if (stuckCount == 0 && aboveThreshold.Count == 0)
        {
            logger.LogInformation("The daily check for {Day} found nothing.", day);
            return;
        }

        logger.LogWarning("The daily check for {Day} found {StuckCount} Stuck orders and {StoreCount} stores above the failure rate.", day, stuckCount, aboveThreshold.Count);
        DailyCheckFindings findings = new(day, stuckCount, aboveThreshold);
        await alerts.RaiseDailyCheckAsync(findings, cancellationToken);
    }

    private static DateOnly PreviousDay(DateTimeOffset now, TimeSpan offset)
    {
        DateTimeOffset local = now.ToOffset(offset);
        var today = DateOnly.FromDateTime(local.DateTime);
        return today.AddDays(-1);
    }

    private static List<StoreFailureRate> AboveThreshold(IReadOnlyList<StoreFailureRate> rates, double threshold)
    {
        List<StoreFailureRate> above = [];
        foreach (StoreFailureRate rate in rates)
        {
            if (rate.Received == 0)
            {
                continue;
            }

            double failureRate = (double)rate.Failed / rate.Received;
            if (failureRate > threshold)
            {
                above.Add(rate);
            }
        }

        return above;
    }
}
