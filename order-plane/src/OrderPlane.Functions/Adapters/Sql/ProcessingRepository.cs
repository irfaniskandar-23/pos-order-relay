using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using OrderPlane.Functions.Adapters.Sql.Tables;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Core.Recovery;
using OrderPlane.Functions.Core.Rules;

namespace OrderPlane.Functions.Adapters.Sql;

/// <summary>
/// The processor's SQL: the claim, the store lookup and the result write (ADR-0003 §6). It never commits: the unit of work does.
/// </summary>
public sealed class ProcessingRepository(RelayDbContext context) : IProcessingRepository
{
    /// <summary>
    /// One statement takes the lease only when it's free and the order is due, so two runs can't both win (ADR-0003 §6, step 1).
    /// <see href="https://learn.microsoft.com/sql/t-sql/queries/output-clause-transact-sql"/>
    /// </summary>
    public async Task<Claim> ClaimAsync(ProcessingRequest request, DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken cancellationToken)
    {
        List<ClaimRow> rows = await context.Database
            .SqlQuery<ClaimRow>($"""
                UPDATE dbo.Orders
                SET LeaseExpiresAt = {leaseUntil}
                OUTPUT inserted.Id, inserted.PlatformStoreId, inserted.AttemptCount, inserted.RerunCount, inserted.LeaseExpiresAt, inserted.PosOrderId
                WHERE Platform = {request.Platform}
                  AND PlatformOrderId = {request.PlatformOrderId}
                  AND (LeaseExpiresAt IS NULL OR LeaseExpiresAt < {now})
                  AND (Status IN ('RECEIVED', 'QUEUED') OR (Status = 'RETRY_SCHEDULED' AND NextTryAt <= {now}))
                """)
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return await WhyNotClaimedAsync(request, now, cancellationToken);
        }

        ClaimRow row = rows[0];
        LatestVersion latest = await context.OrderVersions
            .Where(version => version.OrderId == row.Id)
            .OrderByDescending(version => version.Version)
            .Select(version => new LatestVersion(version.Version, version.RawPayload))
            .FirstAsync(cancellationToken);

        ClaimedOrder order = new(row.Id, latest.Version, latest.RawPayload, row.PlatformStoreId, row.AttemptCount, row.RerunCount, row.LeaseExpiresAt, row.PosOrderId);
        return new Claim(order, ClaimState.Claimed, null);
    }

    public async Task<PosStoreRef?> FindStoreAsync(string platform, string platformStoreId, CancellationToken cancellationToken)
    {
        return await context.PlatformStores
            .Where(store => store.Platform == platform && store.PlatformStoreId == platformStoreId)
            .Join(context.PosStores, platformStore => platformStore.PosStoreId, posStore => posStore.PosStoreId, (platformStore, posStore) => new PosStoreRef(posStore.PosStoreId, posStore.PosCustomerId))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<HealthCheckTarget?> FindHealthCheckTargetAsync(string platform, string platformOrderId, CancellationToken cancellationToken)
    {
        SavedStore? saved = await context.Orders
            .Where(order => order.Platform == platform && order.PlatformOrderId == platformOrderId)
            .Where(order => order.PosStoreId != null && order.PosCustomerId != null)
            .Select(order => new SavedStore(order.Id, order.PosStoreId!.Value, order.PosCustomerId!.Value))
            .SingleOrDefaultAsync(cancellationToken);

        if (saved is null)
        {
            return null;
        }

        string rawPayload = await context.OrderVersions
            .Where(version => version.OrderId == saved.OrderId)
            .OrderByDescending(version => version.Version)
            .Select(version => version.RawPayload)
            .FirstAsync(cancellationToken);

        return new HealthCheckTarget(saved.OrderId, rawPayload, saved.PosStoreId, saved.PosCustomerId);
    }

    /// <summary>
    /// The result row is added only when the guarded update found our lease, so a replayed commit adds nothing (ADR-0026 §2).
    /// </summary>
    public async Task<bool> WriteResultAsync(ResultWrite write, DateTimeOffset now, CancellationToken cancellationToken)
    {
        int updated = await context.Orders
            .Where(order => order.Id == write.OrderId && order.LeaseExpiresAt == write.Lease)
            .Where(order => order.Status == OrderStatus.Received || order.Status == OrderStatus.Queued || order.Status == OrderStatus.RetryScheduled)
            .ExecuteUpdateAsync(setters => Record(setters, write, now), cancellationToken);

        if (updated == 0)
        {
            return false;
        }

        context.ProcessingResults.Add(ToResultRow(write));
        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>
    /// A newer version keeps the status (ADR-0003 §6, step 7); a completed order keeps no reason (CK_Orders_ReasonCode).
    /// </summary>
    private void Record(UpdateSettersBuilder<Order> setters, ResultWrite write, DateTimeOffset now)
    {
        short claimed = write.Version;
        OrderStatus status = write.Status;
        string? reasonCode = write.ReasonCode;
        if (status == OrderStatus.Completed)
        {
            reasonCode = null;
        }

        DateTimeOffset? nextTryAt = write.NextTryAt;

        setters.SetProperty(order => order.StatusChangedAt, order => context.OrderVersions.Any(version => version.OrderId == order.Id && version.Version > claimed) || order.Status == status ? order.StatusChangedAt : now);
        setters.SetProperty(order => order.Status, order => context.OrderVersions.Any(version => version.OrderId == order.Id && version.Version > claimed) ? order.Status : status);
        setters.SetProperty(order => order.ReasonCode, order => context.OrderVersions.Any(version => version.OrderId == order.Id && version.Version > claimed) ? order.ReasonCode : reasonCode);
        setters.SetProperty(order => order.NextTryAt, order => context.OrderVersions.Any(version => version.OrderId == order.Id && version.Version > claimed) ? order.NextTryAt : nextTryAt);
        setters.SetProperty(order => order.LeaseExpiresAt, (DateTimeOffset?)null);

        if (write.AttemptNumber is not null)
        {
            setters.SetProperty(order => order.AttemptCount, order => context.OrderVersions.Any(version => version.OrderId == order.Id && version.Version > claimed) ? order.AttemptCount : (short)(order.AttemptCount + 1));
        }

        if (write.Store is not null)
        {
            Guid posStoreId = write.Store.PosStoreId;
            int posCustomerId = write.Store.PosCustomerId;
            setters.SetProperty(order => order.PosStoreId, posStoreId);
            setters.SetProperty(order => order.PosCustomerId, posCustomerId);
        }

        if (write.PosOrderId is not null)
        {
            int posOrderId = write.PosOrderId.Value;
            setters.SetProperty(order => order.PosOrderId, posOrderId);
            setters.SetProperty(order => order.SyncedVersion, claimed);
        }
    }

    private async Task<Claim> WhyNotClaimedAsync(ProcessingRequest request, DateTimeOffset now, CancellationToken cancellationToken)
    {
        OrderState? state = await context.Orders
            .Where(order => order.PlatformOrderId == request.PlatformOrderId && order.Platform == request.Platform)
            .Select(order => new OrderState(order.Id, order.Status, order.NextTryAt, order.LeaseExpiresAt))
            .SingleOrDefaultAsync(cancellationToken);

        if (state is null)
        {
            return new Claim(null, ClaimState.NotFound, null);
        }

        if (IsDue(state, now))
        {
            HeldLease held = new(state.Id, HeldUntil(state, now));
            return new Claim(null, ClaimState.LeaseHeld, held);
        }

        return new Claim(null, ClaimState.NotDue, null);
    }

    /// <summary>
    /// A holder that finished between the claim and this read left no lease, so the wait ends now.
    /// </summary>
    private static DateTimeOffset HeldUntil(OrderState state, DateTimeOffset now)
    {
        if (state.LeaseExpiresAt is null)
        {
            return now;
        }

        return state.LeaseExpiresAt.Value;
    }

    private static bool IsDue(OrderState state, DateTimeOffset now)
    {
        if (state.Status == OrderStatus.Received || state.Status == OrderStatus.Queued)
        {
            return true;
        }

        return state.Status == OrderStatus.RetryScheduled && state.NextTryAt <= now;
    }

    private static ProcessingResult ToResultRow(ResultWrite write)
    {
        return new ProcessingResult
        {
            OrderId = write.OrderId,
            Version = write.Version,
            PosCall = write.Call,
            PosHttpResponseStatusCode = (short?)write.StatusCode,
            IdempotencyKey = write.IdempotencyKey,
            PosCallDurationMs = write.DurationMs,
            ResultStatus = write.Status,
            ReasonCode = write.ReasonCode,
            AttemptNumber = write.AttemptNumber,
            ErrorDetail = write.ErrorDetail,
            TraceId = write.TraceId,
        };
    }

    /// <summary>
    /// The columns the claim's <c>OUTPUT</c> returns; the names must match.
    /// </summary>
    private sealed class ClaimRow
    {
        public long Id { get; set; }

        public string PlatformStoreId { get; set; } = "";

        public short AttemptCount { get; set; }

        public short RerunCount { get; set; }

        public DateTimeOffset LeaseExpiresAt { get; set; }

        public int? PosOrderId { get; set; }
    }

    private sealed record SavedStore(
        long OrderId,

        Guid PosStoreId,

        int PosCustomerId
    );

    private sealed record LatestVersion(
        short Version,

        string RawPayload
    );

    private sealed record OrderState(
        long Id,

        OrderStatus Status,

        DateTimeOffset? NextTryAt,

        DateTimeOffset? LeaseExpiresAt
    );
}
