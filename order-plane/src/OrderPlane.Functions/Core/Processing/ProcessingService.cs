using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.Functions.Core.Rules;

namespace OrderPlane.Functions.Core.Processing;

/// <summary>
/// The processor's use case: one run of ADR-0003 §6 for a new order, ending in one result write (M1.11a design).
/// </summary>
public sealed class ProcessingService(
    IProcessingRepository repository,
    IUnitOfWork unitOfWork,
    IPlatformAdapters adapters,
    IPosKeys keys,
    IPos pos,
    IOptions<ProcessorOptions> options,
    TimeProvider time,
    ILogger<ProcessingService> logger)
{
    /// <summary>
    /// The size of <c>ProcessingResults.ErrorDetail</c> (data model).
    /// </summary>
    private const int ErrorDetailMaxLength = 2000;

    public async Task<Settlement> ProcessAsync(ProcessingRequest request, CancellationToken cancellationToken)
    {
        DateTimeOffset now = time.GetUtcNow();
        DateTimeOffset leaseUntil = now + options.Value.Lease;
        Claim claim = await repository.ClaimAsync(request, now, leaseUntil, cancellationToken);

        if (claim.State == ClaimState.LeaseHeld)
        {
            logger.LogInformation("Order {Platform}:{PlatformOrderId} is leased by another run; waiting for the message lock.", request.Platform, request.PlatformOrderId);
            return Settlement.LeaveForLock;
        }

        if (claim.State != ClaimState.Claimed)
        {
            logger.LogInformation("Order {Platform}:{PlatformOrderId} needs no work ({State}).", request.Platform, request.PlatformOrderId, claim.State);
            return Settlement.Complete;
        }

        ResultWrite write = await RunAsync(request, claim.Order!, cancellationToken);
        bool written = await WriteAsync(write, cancellationToken);
        if (!written)
        {
            logger.LogWarning("Order {Platform}:{PlatformOrderId} lost its lease before the result was written; nothing was saved.", request.Platform, request.PlatformOrderId);
        }

        return Settlement.Complete;
    }

    /// <summary>
    /// The result and the order's status commit together, or not at all (ADR-0003 §6, step 7).
    /// </summary>
    private async Task<bool> WriteAsync(ResultWrite write, CancellationToken cancellationToken)
    {
        bool written = false;

        async Task WriteOnceAsync(CancellationToken attemptToken)
        {
            written = await repository.WriteResultAsync(write, time.GetUtcNow(), attemptToken);
        }

        await unitOfWork.RunInTransactionAsync(WriteOnceAsync, cancellationToken);
        return written;
    }

    private async Task<ResultWrite> RunAsync(ProcessingRequest request, ClaimedOrder order, CancellationToken cancellationToken)
    {
        ResultWrite notCalled = NotCalled(order, OrderStatus.RequireSetup, ReasonCodes.StoreNotSetUp, null, null);

        PosStoreRef? store = await repository.FindStoreAsync(request.Platform, order.PlatformStoreId, cancellationToken);
        if (store is null)
        {
            return notCalled;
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
        PosAnswer answer = await pos.CreateAsync(mapping.Order, store.PosStoreId, key, idempotencyKey, cancellationToken);
        return Called(order, store, idempotencyKey, answer);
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

        short? attemptNumber = null;
        if (decision.UsesAttempt)
        {
            attemptNumber = (short)(order.AttemptCount + 1);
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
            NextTryAt(decision, answer));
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
    /// Parked orders wait for M2's retry; a busy POS says itself when to come back (ADR-0003 §7).
    /// </summary>
    private DateTimeOffset? NextTryAt(Decision decision, PosAnswer answer)
    {
        if (decision.Status != OrderStatus.RetryScheduled)
        {
            return null;
        }

        DateTimeOffset now = time.GetUtcNow();
        if (decision.ReasonCode == ReasonCodes.RateLimited && answer.RetryAt is not null)
        {
            return answer.RetryAt;
        }

        if (decision.ReasonCode == ReasonCodes.RateLimited && answer.RetryAfter is not null)
        {
            return now + answer.RetryAfter.Value;
        }

        return now + options.Value.FirstRetryDelay;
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
