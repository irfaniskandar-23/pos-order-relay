using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.Functions.Core.Recovery;
using OrderPlane.Functions.Core.Rules;

namespace OrderPlane.Functions.Core.Processing;

/// <summary>
/// The processor's use case: one run of ADR-0003 §6, ending in one result write (M1.11a, M1.12a designs).
/// </summary>
public sealed class ProcessingService(
    IProcessingRepository repository,
    IBreakerRepository breakers,
    IRecoveryRepository recovery,
    IUnitOfWork unitOfWork,
    IPlatformAdapters adapters,
    IPosKeys keys,
    IPos pos,
    IOutboxRepository outbox,
    IOutboxSender sender,
    IOptions<ProcessorOptions> options,
    IOptions<SweepOptions> sweepOptions,
    TimeProvider time,
    ILogger<ProcessingService> logger)
{
    /// <summary>
    /// The size of <c>ProcessingResults.ErrorDetail</c> (data model).
    /// </summary>
    private const int ErrorDetailMaxLength = 2000;

    private const int Conflict = 409;

    /// <summary>
    /// The claim needs the lease strictly past, and our clock and Service Bus's may differ (M1.12b design).
    /// </summary>
    private static readonly TimeSpan _rescheduleMargin = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The update after a 409 is a different request from the create, so it gets its own key (ADR-0003 §6).
    /// </summary>
    private const string UpdateKeySuffix = ":update";

    /// <summary>
    /// What every POS call in one run shares.
    /// </summary>
    /// <summary>
    /// Whether the result was written, and the parked orders its completion released.
    /// </summary>
    private sealed record WriteOutcome(
        bool Written,

        IReadOnlyList<ReleasedOrder> Released
    );

    private sealed record PosOrderCall(
        ClaimedOrder Claimed,

        PosStoreRef Store,

        StandardOrder Order,

        string PosKey,

        string IdempotencyKey
    );

    public async Task<Settlement> ProcessAsync(ProcessingRequest request, CancellationToken cancellationToken)
    {
        DateTimeOffset now = time.GetUtcNow();
        DateTimeOffset leaseUntil = now + options.Value.Lease;
        Claim claim = await repository.ClaimAsync(request, now, leaseUntil, cancellationToken);

        if (claim.State == ClaimState.LeaseHeld)
        {
            return await RescheduleAsync(request, claim.Held!, cancellationToken);
        }

        if (claim.State != ClaimState.Claimed)
        {
            logger.LogInformation("Order {Platform}:{PlatformOrderId} needs no work ({State}).", request.Platform, request.PlatformOrderId, claim.State);
            return Settlement.Complete;
        }

        ResultWrite write = await RunAsync(request, claim.Order!, cancellationToken);
        WriteOutcome outcome = await WriteAsync(request, write, cancellationToken);
        if (!outcome.Written)
        {
            logger.LogWarning("Order {Platform}:{PlatformOrderId} lost its lease before the result was written; nothing was saved.", request.Platform, request.PlatformOrderId);
            return Settlement.Complete;
        }

        await sender.SendUnsentAsync(request.Platform, request.PlatformOrderId, cancellationToken);
        await SendReleasedAsync(outcome.Released, cancellationToken);
        return Settlement.Complete;
    }

    /// <summary>
    /// A row left unsent here is the sweep's to send; this run's own order is already settled (ADR-0003 §5).
    /// </summary>
    private async Task SendReleasedAsync(IReadOnlyList<ReleasedOrder> released, CancellationToken cancellationToken)
    {
        if (released.Count > 0)
        {
            logger.LogInformation("Released {Count} parked orders after a completion.", released.Count);
        }

        foreach (ReleasedOrder order in released)
        {
            await sender.SendUnsentAsync(order.Platform, order.PlatformOrderId, cancellationToken);
        }
    }

    /// <summary>
    /// The end-of-run sweep: rows other writers left unsent. A failure is only logged; the message is settled (M2 design).
    /// </summary>
    public async Task SweepLeftoversAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset createdBefore = time.GetUtcNow() - sweepOptions.Value.MinimumAge;
        bool allSent = await sender.SendAllUnsentAsync(createdBefore, cancellationToken);
        if (!allSent)
        {
            logger.LogWarning("The end-of-run sweep left outbox rows unsent; a later sweep sends them.");
        }
    }

    /// <summary>
    /// Another run holds the lease: send this message again for after it (ADR-0003 §6, step 1).
    /// </summary>
    private async Task<Settlement> RescheduleAsync(ProcessingRequest request, HeldLease held, CancellationToken cancellationToken)
    {
        DateTimeOffset scheduledAt = held.ExpiresAt + _rescheduleMargin;
        OrderMessage message = new(request.Platform, request.PlatformOrderId, request.PlatformShortOrderNumber, request.ProcessingType);

        async Task AddRowAsync(CancellationToken attemptToken)
        {
            await outbox.AddAsync(held.OrderId, message, scheduledAt, attemptToken);
        }

        await unitOfWork.RunInTransactionAsync(AddRowAsync, cancellationToken);
        logger.LogInformation("Order {Platform}:{PlatformOrderId} is leased by another run; rescheduled for {ScheduledAt}.", request.Platform, request.PlatformOrderId, scheduledAt);

        bool allSent = await sender.SendUnsentAsync(request.Platform, request.PlatformOrderId, cancellationToken);
        if (!allSent)
        {
            return Settlement.LeaveForLock;
        }

        return Settlement.Complete;
    }

    /// <summary>
    /// The result, the order's status and the outbox rows it needs commit together, or not at all (ADR-0003 §6, step 7).
    /// </summary>
    private async Task<WriteOutcome> WriteAsync(ProcessingRequest request, ResultWrite write, CancellationToken cancellationToken)
    {
        WriteOutcome outcome = new(false, []);

        async Task WriteOnceAsync(CancellationToken attemptToken)
        {
            outcome = new WriteOutcome(false, []);
            bool written = await repository.WriteResultAsync(write, time.GetUtcNow(), attemptToken);
            if (written)
            {
                IReadOnlyList<ReleasedOrder> released = await AddFollowUpsAsync(request, write, attemptToken);
                outcome = new WriteOutcome(true, released);
            }
        }

        await unitOfWork.RunInTransactionAsync(WriteOnceAsync, cancellationToken);
        return outcome;
    }

    /// <summary>
    /// A parked order's retry is a scheduled outbox row, written with its status (ADR-0003 §5, §7).
    /// </summary>
    private async Task<IReadOnlyList<ReleasedOrder>> AddFollowUpsAsync(ProcessingRequest request, ResultWrite write, CancellationToken cancellationToken)
    {
        if (write.Status == OrderStatus.RetryScheduled)
        {
            OrderMessage retry = Message(request, ProcessingType.Retry);
            await outbox.AddAsync(write.OrderId, retry, write.NextTryAt, cancellationToken);
        }

        if (write.Store is null)
        {
            return [];
        }

        await RecordBreakerAsync(request, write, write.Store.PosStoreId, cancellationToken);
        if (write.Status != OrderStatus.Completed)
        {
            return [];
        }

        return await ReleaseParkedAsync(write.Store.PosStoreId, cancellationToken);
    }

    /// <summary>
    /// A completion proves the store is set up, so its parked orders try again (ADR-0003 §9).
    /// </summary>
    private async Task<IReadOnlyList<ReleasedOrder>> ReleaseParkedAsync(Guid posStoreId, CancellationToken cancellationToken)
    {
        IReadOnlyList<ReleasedOrder> released = await recovery.ReleaseParkedAsync(posStoreId, time.GetUtcNow(), cancellationToken);
        foreach (ReleasedOrder order in released)
        {
            OrderMessage release = new(order.Platform, order.PlatformOrderId, order.PlatformShortOrderNumber, ProcessingType.SetupRelease);
            await outbox.AddAsync(order.OrderId, release, null, cancellationToken);
        }

        return released;
    }

    /// <summary>
    /// Only the run whose update opened the breaker writes the health check, so an outage has one (data model).
    /// </summary>
    private async Task RecordBreakerAsync(ProcessingRequest request, ResultWrite write, Guid posStoreId, CancellationToken cancellationToken)
    {
        BreakerEffect effect = BreakerRules.EffectOf(write.Call, write.StatusCode);
        DateTimeOffset now = time.GetUtcNow();
        if (effect == BreakerEffect.Up)
        {
            await breakers.RecordUpAsync(posStoreId, now, cancellationToken);
            return;
        }

        if (effect != BreakerEffect.Down)
        {
            return;
        }

        DateTimeOffset healthCheckAt = now + options.Value.HealthCheckInterval;
        bool opened = await breakers.RecordDownAsync(posStoreId, options.Value.BreakerThreshold, now, healthCheckAt, cancellationToken);
        if (!opened)
        {
            return;
        }

        logger.LogWarning("POS store {PosStoreId} stopped answering; its breaker is open until a health check at {HealthCheckAt}.", posStoreId, healthCheckAt);
        OrderMessage healthCheck = Message(request, ProcessingType.HealthCheck);
        await outbox.AddAsync(write.OrderId, healthCheck, healthCheckAt, cancellationToken);
    }

    private static OrderMessage Message(ProcessingRequest request, ProcessingType processingType)
    {
        return new OrderMessage(request.Platform, request.PlatformOrderId, request.PlatformShortOrderNumber, processingType);
    }

    private async Task<ResultWrite> RunAsync(ProcessingRequest request, ClaimedOrder order, CancellationToken cancellationToken)
    {
        ResultWrite notCalled = NotCalled(order, OrderStatus.RequireSetup, ReasonCodes.StoreNotSetUp, null, null);

        PosStoreRef? store = await repository.FindStoreAsync(request.Platform, order.PlatformStoreId, cancellationToken);
        if (store is null)
        {
            return notCalled;
        }

        BreakerState? breaker = await breakers.FindAsync(store.PosStoreId, cancellationToken);
        if (breaker is null)
        {
            logger.LogWarning("POS store {PosStoreId} has no breaker row, so its breaker can't open.", store.PosStoreId);
        }
        else if (breaker.IsOpen)
        {
            return WaitingForHealthCheck(order, store, breaker.NextHealthCheckAt!.Value);
        }

        OrderMapping mapping = Map(request.Platform, order.RawPayload);
        if (mapping.Order is null)
        {
            return NotCalled(order, OrderStatus.Rejected, ReasonCodes.MappingFailed, mapping.Problem, store);
        }

        string? key = keys.Find(store.PosCustomerId);
        if (string.IsNullOrEmpty(key))
        {
            return NotCalled(order, OrderStatus.RequireSetup, ReasonCodes.PosKeyMissing, null, store);
        }

        string idempotencyKey = $"{request.Platform}:{request.PlatformOrderId}:v{order.Version}:r{order.RerunCount}";
        PosOrderCall call = new(order, store, mapping.Order, key, idempotencyKey);
        if (order.PosOrderId is not null)
        {
            return await UpdateAsync(call, order.PosOrderId.Value, cancellationToken);
        }

        PosAnswer created = await pos.CreateAsync(mapping.Order, store.PosStoreId, key, idempotencyKey, cancellationToken);
        if (created.Call == PosCall.Answered && created.StatusCode == Conflict)
        {
            return await FindAndUpdateAsync(call, created, cancellationToken);
        }

        return Called(order, store, idempotencyKey, created);
    }

    /// <summary>
    /// A synced order, such as an edit of a completed one, is updated, never created again (ADR-0003 §6, step 6).
    /// </summary>
    private async Task<ResultWrite> UpdateAsync(PosOrderCall call, int posOrderId, CancellationToken cancellationToken)
    {
        PosAnswer updated = await pos.UpdateAsync(call.Order, call.Store.PosStoreId, posOrderId, call.PosKey, call.IdempotencyKey, cancellationToken);
        return Synced(call, updated, posOrderId);
    }

    /// <summary>
    /// A 409 proves the order exists, not which version: look it up and update it (ADR-0003 §6, M1.12a design).
    /// </summary>
    private async Task<ResultWrite> FindAndUpdateAsync(PosOrderCall call, PosAnswer created, CancellationToken cancellationToken)
    {
        PosAnswer found = await pos.FindAsync(call.Order.ExternalOrderId, call.PosKey, cancellationToken);
        int durationMs = created.DurationMs + found.DurationMs;
        Decision lookup = LookupDecision(found);
        if (lookup.Status != OrderStatus.Completed)
        {
            PosAnswer failed = found with { DurationMs = durationMs };
            return Recorded(call.Claimed, call.Store, call.IdempotencyKey, failed, lookup);
        }

        int posOrderId = found.PosOrderId!.Value;
        string updateKey = call.IdempotencyKey + UpdateKeySuffix;
        PosAnswer updated = await pos.UpdateAsync(call.Order, call.Store.PosStoreId, posOrderId, call.PosKey, updateKey, cancellationToken);
        PosAnswer wholeRun = updated with { DurationMs = durationMs + updated.DurationMs };

        ResultWrite write = Synced(call, wholeRun, posOrderId);
        if (write.Status != OrderStatus.Completed)
        {
            return write;
        }

        return write with { ReasonCode = ReasonCodes.AlreadyInPos };
    }

    /// <summary>
    /// The 409 proved the POS holds the order, so a refused lookup is a POS error, never a rejection (M1.12a design).
    /// </summary>
    private static Decision LookupDecision(PosAnswer found)
    {
        Decision decision = ResultRules.Decide(found);
        if (decision.Status == OrderStatus.Rejected)
        {
            return ResultRules.PosError();
        }

        return decision;
    }

    /// <summary>
    /// The POS number is set once, so an update answering another number isn't taken as synced (data model: Orders).
    /// </summary>
    private ResultWrite Synced(PosOrderCall call, PosAnswer answer, int posOrderId)
    {
        Decision decision = ResultRules.Decide(answer);
        if (decision.Status != OrderStatus.Completed || answer.PosOrderId == posOrderId)
        {
            return Recorded(call.Claimed, call.Store, call.IdempotencyKey, answer, decision);
        }

        string problem = $"The POS answered order {answer.PosOrderId} for order {posOrderId}.";
        PosAnswer renumbered = answer with { ErrorBody = problem };
        return Recorded(call.Claimed, call.Store, call.IdempotencyKey, renumbered, ResultRules.PosError());
    }

    private OrderMapping Map(string platform, string rawPayload)
    {
        IPlatformAdapter? adapter = adapters.Find(platform);
        if (adapter is null)
        {
            return OrderMapping.Refused($"No adapter for platform {platform}.");
        }

        return adapter.ToStandardOrder(rawPayload);
    }

    private ResultWrite Called(ClaimedOrder order, PosStoreRef store, string idempotencyKey, PosAnswer answer)
    {
        Decision decision = ResultRules.Decide(answer);
        return Recorded(order, store, idempotencyKey, answer, decision);
    }

    private ResultWrite Recorded(ClaimedOrder order, PosStoreRef store, string idempotencyKey, PosAnswer answer, Decision answered)
    {
        short? attemptNumber = null;
        Decision decision = answered;
        if (answered.UsesAttempt)
        {
            short tryNumber = (short)(order.AttemptCount + 1);
            attemptNumber = tryNumber;
            decision = ResultRules.ApplyAttemptLimit(answered, tryNumber, options.Value.AttemptLimit);
        }

        int? posOrderId = null;
        string? errorDetail = Cut(answer.ErrorBody);
        if (decision.Status == OrderStatus.Completed)
        {
            posOrderId = answer.PosOrderId;
            errorDetail = null;
        }

        return new ResultWrite(
            order.OrderId,
            order.Version,
            order.LeaseExpiresAt,
            decision.Status,
            decision.ReasonCode,
            answer.Call,
            answer.StatusCode,
            idempotencyKey,
            answer.DurationMs,
            attemptNumber,
            errorDetail,
            CurrentTraceId(),
            store,
            posOrderId,
            NextTryAt(decision, answer, attemptNumber));
    }

    /// <summary>
    /// The POS isn't called and no attempt is used; waiting orders wake spread out after the health check (ADR-0003 §9).
    /// </summary>
    private ResultWrite WaitingForHealthCheck(ClaimedOrder order, PosStoreRef store, DateTimeOffset nextHealthCheckAt)
    {
        TimeSpan spread = options.Value.HealthCheckInterval * Random.Shared.NextDouble();
        ResultWrite waiting = NotCalled(order, OrderStatus.RetryScheduled, ReasonCodes.PosUnavailable, null, store);
        return waiting with { NextTryAt = nextHealthCheckAt + spread };
    }

    private ResultWrite NotCalled(ClaimedOrder order, OrderStatus status, string reasonCode, string? errorDetail, PosStoreRef? store)
    {
        return new ResultWrite(
            order.OrderId,
            order.Version,
            order.LeaseExpiresAt,
            status,
            reasonCode,
            PosCall.NotCalled,
            null,
            null,
            null,
            null,
            Cut(errorDetail),
            CurrentTraceId(),
            store,
            null,
            null);
    }

    /// <summary>
    /// Backoff with jitter; a busy POS says itself when to come back (ADR-0003 §7, M2 design).
    /// </summary>
    private DateTimeOffset? NextTryAt(Decision decision, PosAnswer answer, short? attemptNumber)
    {
        if (decision.Status != OrderStatus.RetryScheduled)
        {
            return null;
        }

        DateTimeOffset now = time.GetUtcNow();
        TimeSpan? retryAfter = RetryAfter(decision, answer, now);
        if (retryAfter is not null)
        {
            double extra = RetrySchedule.ExtraFrom(Random.Shared.NextDouble());
            return now + RetrySchedule.RateLimitedWait(retryAfter.Value, extra);
        }

        short tryNumber = 1;
        if (attemptNumber is not null)
        {
            tryNumber = attemptNumber.Value;
        }

        double jitter = RetrySchedule.JitterFrom(Random.Shared.NextDouble());
        return now + RetrySchedule.Delay(tryNumber, options.Value.FirstRetryDelay, options.Value.MaxRetryDelay, jitter);
    }

    private static TimeSpan? RetryAfter(Decision decision, PosAnswer answer, DateTimeOffset now)
    {
        if (decision.ReasonCode != ReasonCodes.RateLimited)
        {
            return null;
        }

        if (answer.RetryAt is not null)
        {
            return answer.RetryAt.Value - now;
        }

        return answer.RetryAfter;
    }

    private static string? Cut(string? text)
    {
        if (text is null || text.Length <= ErrorDetailMaxLength)
        {
            return text;
        }

        return text[..ErrorDetailMaxLength];
    }

    private static string? CurrentTraceId()
    {
        Activity? activity = Activity.Current;
        if (activity is null)
        {
            return null;
        }

        return activity.TraceId.ToHexString();
    }
}
