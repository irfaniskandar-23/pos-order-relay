using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Core.Rules;

namespace OrderPlane.Functions.Core.Recovery;

/// <summary>
/// Closes an open breaker or schedules its next check; no lease, no result row (ADR-0003 §9, M2 design).
/// </summary>
public sealed class HealthCheckService(
    IProcessingRepository repository,
    IBreakerRepository breakers,
    IUnitOfWork unitOfWork,
    IPlatformAdapters adapters,
    IPosKeys keys,
    IPos pos,
    IOutboxRepository outbox,
    IOutboxSender sender,
    IOptions<ProcessorOptions> options,
    TimeProvider time,
    ILogger<HealthCheckService> logger)
{
    public async Task<Settlement> CheckAsync(ProcessingRequest request, CancellationToken cancellationToken)
    {
        HealthCheckTarget? target = await repository.FindHealthCheckTargetAsync(request.Platform, request.PlatformOrderId, cancellationToken);
        if (target is null)
        {
            logger.LogWarning("Health check for order {Platform}:{PlatformOrderId} found no saved POS store; nothing to check.", request.Platform, request.PlatformOrderId);
            return Settlement.Complete;
        }

        BreakerState? breaker = await breakers.FindAsync(target.PosStoreId, cancellationToken);
        if (breaker is null || !breaker.IsOpen)
        {
            logger.LogInformation("POS store {PosStoreId}'s breaker is already closed; no health check needed.", target.PosStoreId);
            return Settlement.Complete;
        }

        DateTimeOffset seen = breaker.NextHealthCheckAt!.Value;
        bool answers = await PosAnswersAsync(request, target, cancellationToken);
        if (answers)
        {
            await CloseAsync(target, seen, cancellationToken);
            return Settlement.Complete;
        }

        return await RescheduleAsync(request, target, breaker.OpenedAt!.Value, seen, cancellationToken);
    }

    /// <summary>
    /// Without a mapping or a key the POS can't be tested, so the check lets each order meet its own problem (M2 design).
    /// </summary>
    private async Task<bool> PosAnswersAsync(ProcessingRequest request, HealthCheckTarget target, CancellationToken cancellationToken)
    {
        IPlatformAdapter? adapter = adapters.Find(request.Platform);
        if (adapter is null)
        {
            logger.LogWarning("Health check has no adapter for platform {Platform}; closing the breaker.", request.Platform);
            return true;
        }

        OrderMapping mapping = adapter.ToStandardOrder(target.RawPayload);
        if (mapping.Order is null)
        {
            logger.LogWarning("Health check can't map order {Platform}:{PlatformOrderId}; closing the breaker.", request.Platform, request.PlatformOrderId);
            return true;
        }

        string? key = keys.Find(target.PosCustomerId);
        if (string.IsNullOrEmpty(key))
        {
            logger.LogWarning("Health check has no POS key for customer {PosCustomerId}; closing the breaker.", target.PosCustomerId);
            return true;
        }

        PosAnswer answer = await pos.FindAsync(mapping.Order.ExternalOrderId, key, cancellationToken);
        BreakerEffect effect = BreakerRules.EffectOf(answer.Call, answer.StatusCode);
        return effect != BreakerEffect.Down;
    }

    private async Task CloseAsync(HealthCheckTarget target, DateTimeOffset seen, CancellationToken cancellationToken)
    {
        bool closed = false;

        async Task CloseOnceAsync(CancellationToken attemptToken)
        {
            closed = await breakers.CloseAsync(target.PosStoreId, seen, time.GetUtcNow(), attemptToken);
        }

        await unitOfWork.RunInTransactionAsync(CloseOnceAsync, cancellationToken);
        if (closed)
        {
            logger.LogInformation("POS store {PosStoreId} answers again; its breaker is closed.", target.PosStoreId);
        }
    }

    /// <summary>
    /// The guarded move and the next health check row commit together, so a redelivery adds no second check (M2 design).
    /// </summary>
    private async Task<Settlement> RescheduleAsync(ProcessingRequest request, HealthCheckTarget target, DateTimeOffset openedAt, DateTimeOffset seen, CancellationToken cancellationToken)
    {
        DateTimeOffset now = time.GetUtcNow();
        TimeSpan wait = BreakerRules.NextHealthCheckWait(now - openedAt, options.Value.HealthCheckInterval, options.Value.MaxHealthCheckInterval);
        DateTimeOffset next = now + wait;
        OrderMessage healthCheck = new(request.Platform, request.PlatformOrderId, request.PlatformShortOrderNumber, ProcessingType.HealthCheck);
        bool moved = false;

        async Task RescheduleOnceAsync(CancellationToken attemptToken)
        {
            moved = await breakers.RescheduleHealthCheckAsync(target.PosStoreId, seen, next, now, attemptToken);
            if (moved)
            {
                await outbox.AddAsync(target.OrderId, healthCheck, next, attemptToken);
            }
        }

        await unitOfWork.RunInTransactionAsync(RescheduleOnceAsync, cancellationToken);
        if (!moved)
        {
            logger.LogInformation("Another health check already moved POS store {PosStoreId}'s breaker on.", target.PosStoreId);
            return Settlement.Complete;
        }

        logger.LogWarning("POS store {PosStoreId} still isn't answering; next health check at {HealthCheckAt}.", target.PosStoreId, next);
        bool allSent = await sender.SendUnsentAsync(request.Platform, request.PlatformOrderId, cancellationToken);
        if (!allSent)
        {
            return Settlement.LeaveForLock;
        }

        return Settlement.Complete;
    }
}
