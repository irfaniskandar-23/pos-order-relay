using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.Functions.Core.Recovery;
using OrderPlane.Functions.Core.Rules;

namespace OrderPlane.Functions.Adapters.Sql;

/// <summary>
/// The release's guarded updates and the daily check's counts (ADR-0003 §8, §9). It never commits.
/// </summary>
public sealed class RecoveryRepository(RelayDbContext context) : IRecoveryRepository
{
    /// <summary>
    /// The fixed status lets SQL use <c>IX_Orders_RequireSetup</c> (data model: indexes).
    /// <see href="https://learn.microsoft.com/sql/relational-databases/indexes/create-filtered-indexes"/>
    /// </summary>
    public async Task<IReadOnlyList<ReleasedOrder>> ReleaseParkedAsync(Guid posStoreId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        List<ReleasedRow> rows = await context.Database
            .SqlQuery<ReleasedRow>($"""
                UPDATE dbo.Orders
                SET Status = 'QUEUED',
                    ReasonCode = NULL,
                    AttemptCount = 0,
                    NextTryAt = NULL,
                    StatusChangedAt = {now}
                OUTPUT inserted.Id, inserted.Platform, inserted.PlatformOrderId, inserted.PlatformShortOrderNumber
                WHERE Status = 'REQUIRE_SETUP'
                  AND (PosStoreId = {posStoreId}
                       OR EXISTS (SELECT 1
                                  FROM dbo.PlatformStores AS link
                                  WHERE link.Platform = dbo.Orders.Platform
                                    AND link.PlatformStoreId = dbo.Orders.PlatformStoreId
                                    AND link.PosStoreId = {posStoreId}))
                """)
            .ToListAsync(cancellationToken);

        return ToReleased(rows);
    }

    /// <summary>
    /// If the one released order completes, the release on completion frees the rest (M2 design).
    /// </summary>
    public async Task<IReadOnlyList<ReleasedOrder>> ReleaseOnePerStoreAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        List<ReleasedRow> rows = await context.Database
            .SqlQuery<ReleasedRow>($"""
                WITH Oldest AS (
                    SELECT Id, ROW_NUMBER() OVER (PARTITION BY Platform, PlatformStoreId ORDER BY CreatedAt, Id) AS Position
                    FROM dbo.Orders
                    WHERE Status = 'REQUIRE_SETUP'
                )
                UPDATE dbo.Orders
                SET Status = 'QUEUED',
                    ReasonCode = NULL,
                    AttemptCount = 0,
                    NextTryAt = NULL,
                    StatusChangedAt = {now}
                OUTPUT inserted.Id, inserted.Platform, inserted.PlatformOrderId, inserted.PlatformShortOrderNumber
                WHERE Status = 'REQUIRE_SETUP'
                  AND Id IN (SELECT Id FROM Oldest WHERE Position = 1)
                """)
            .ToListAsync(cancellationToken);

        return ToReleased(rows);
    }

    /// <summary>
    /// The status list lets SQL use <c>IX_Orders_InFlight</c> (data model: indexes).
    /// </summary>
    public async Task<int> CountStuckAsync(DateTimeOffset now, TimeSpan queuedMargin, TimeSpan retryMargin, CancellationToken cancellationToken)
    {
        DateTimeOffset queuedBefore = now - queuedMargin;
        DateTimeOffset retryBefore = now - retryMargin;

        return await context.Orders
            .Where(order => order.Status == OrderStatus.Received || order.Status == OrderStatus.Queued || order.Status == OrderStatus.RetryScheduled)
            .Where(order => ((order.Status == OrderStatus.Received || order.Status == OrderStatus.Queued) && order.StatusChangedAt < queuedBefore)
                || (order.Status == OrderStatus.RetryScheduled && order.NextTryAt < retryBefore))
            .CountAsync(cancellationToken);
    }

    /// <summary>
    /// "Failed" is every order that didn't reach the POS, Stuck included, as S7 counts them (M2 design).
    /// </summary>
    public async Task<IReadOnlyList<StoreFailureRate>> FailureRatesAsync(DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, TimeSpan queuedMargin, TimeSpan retryMargin, CancellationToken cancellationToken)
    {
        DateTimeOffset queuedBefore = now - queuedMargin;
        DateTimeOffset retryBefore = now - retryMargin;

        return await context.Orders
            .Where(order => order.CreatedAt >= from && order.CreatedAt < to)
            .GroupBy(order => new { order.Platform, order.PlatformStoreId })
            .Select(store => new StoreFailureRate(
                store.Key.Platform,
                store.Key.PlatformStoreId,
                store.Count(),
                store.Count(order => order.Status == OrderStatus.Failed
                    || order.Status == OrderStatus.Rejected
                    || order.Status == OrderStatus.RequireSetup
                    || ((order.Status == OrderStatus.Received || order.Status == OrderStatus.Queued) && order.StatusChangedAt < queuedBefore)
                    || (order.Status == OrderStatus.RetryScheduled && order.NextTryAt < retryBefore))))
            .ToListAsync(cancellationToken);
    }

    private static List<ReleasedOrder> ToReleased(List<ReleasedRow> rows)
    {
        List<ReleasedOrder> released = [];
        foreach (ReleasedRow row in rows)
        {
            released.Add(new ReleasedOrder(row.Id, row.Platform, row.PlatformOrderId, row.PlatformShortOrderNumber));
        }

        return released;
    }

    /// <summary>
    /// The columns the release's <c>OUTPUT</c> returns; the names must match.
    /// </summary>
    private sealed class ReleasedRow
    {
        public long Id { get; set; }

        public string Platform { get; set; } = "";

        public string PlatformOrderId { get; set; } = "";

        public string? PlatformShortOrderNumber { get; set; }
    }
}
