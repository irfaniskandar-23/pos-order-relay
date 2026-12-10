using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using OrderPlane.Functions.Adapters.Sql.Tables;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.Functions.Core.Processing;

namespace OrderPlane.Functions.Adapters.Sql;

/// <summary>
/// The breakers' guarded updates (ADR-0003 §9, data model: PosStoreBreakers). It never commits: the unit of work does.
/// </summary>
public sealed class BreakerRepository(RelayDbContext context) : IBreakerRepository
{
    public async Task<BreakerState?> FindAsync(Guid posStoreId, CancellationToken cancellationToken)
    {
        return await context.PosStoreBreakers
            .Where(breaker => breaker.PosStoreId == posStoreId)
            .Select(breaker => new BreakerState(breaker.IsOpen, breaker.OpenedAt, breaker.NextHealthCheckAt))
            .SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// One statement counts and opens, so only one run sees the breaker open and writes the health check (data model).
    /// </summary>
    public async Task<bool> RecordDownAsync(Guid posStoreId, short threshold, DateTimeOffset now, DateTimeOffset nextHealthCheckAt, CancellationToken cancellationToken)
    {
        await CreateIfMissingAsync(posStoreId, now, cancellationToken);

        List<bool> opened = await context.Database
            .SqlQuery<bool>($"""
                UPDATE dbo.PosStoreBreakers
                SET ConsecutiveFailureCount = ConsecutiveFailureCount + 1,
                    IsOpen            = CASE WHEN ConsecutiveFailureCount + 1 >= {threshold} THEN CAST(1 AS bit) ELSE CAST(0 AS bit) END,
                    OpenedAt          = CASE WHEN ConsecutiveFailureCount + 1 >= {threshold} THEN {now} END,
                    NextHealthCheckAt = CASE WHEN ConsecutiveFailureCount + 1 >= {threshold} THEN {nextHealthCheckAt} END,
                    UpdatedAt         = {now}
                OUTPUT inserted.IsOpen AS Value
                WHERE PosStoreId = {posStoreId}
                  AND IsOpen = 0
                """)
            .ToListAsync(cancellationToken);

        return opened.Count == 1 && opened[0];
    }

    public async Task RecordUpAsync(Guid posStoreId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await context.PosStoreBreakers
            .Where(breaker => breaker.PosStoreId == posStoreId)
            .Where(breaker => breaker.ConsecutiveFailureCount > 0 || breaker.IsOpen)
            .ExecuteUpdateAsync(setters => Close(setters, now), cancellationToken);
    }

    public async Task<bool> CloseAsync(Guid posStoreId, DateTimeOffset seenNextHealthCheckAt, DateTimeOffset now, CancellationToken cancellationToken)
    {
        int closed = await context.PosStoreBreakers
            .Where(breaker => breaker.PosStoreId == posStoreId && breaker.IsOpen && breaker.NextHealthCheckAt == seenNextHealthCheckAt)
            .ExecuteUpdateAsync(setters => Close(setters, now), cancellationToken);

        return closed == 1;
    }

    public async Task<bool> RescheduleHealthCheckAsync(Guid posStoreId, DateTimeOffset seenNextHealthCheckAt, DateTimeOffset next, DateTimeOffset now, CancellationToken cancellationToken)
    {
        int moved = await context.PosStoreBreakers
            .Where(breaker => breaker.PosStoreId == posStoreId && breaker.IsOpen && breaker.NextHealthCheckAt == seenNextHealthCheckAt)
            .ExecuteUpdateAsync(setters => Reschedule(setters, next, now), cancellationToken);

        return moved == 1;
    }

    /// <summary>
    /// The key-range lock stops two processors both creating the row (data model: PosStoreBreakers).
    /// </summary>
    private async Task CreateIfMissingAsync(Guid posStoreId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await context.Database.ExecuteSqlAsync($"""
            INSERT INTO dbo.PosStoreBreakers (PosStoreId, IsOpen, ConsecutiveFailureCount, CreatedAt, UpdatedAt)
            SELECT {posStoreId}, CAST(0 AS bit), CAST(0 AS smallint), {now}, {now}
            WHERE NOT EXISTS (
                SELECT 1 FROM dbo.PosStoreBreakers WITH (UPDLOCK, HOLDLOCK)
                WHERE PosStoreId = {posStoreId})
            """, cancellationToken);
    }

    private static void Close(UpdateSettersBuilder<PosStoreBreaker> setters, DateTimeOffset now)
    {
        setters.SetProperty(breaker => breaker.ConsecutiveFailureCount, (short)0);
        setters.SetProperty(breaker => breaker.IsOpen, false);
        setters.SetProperty(breaker => breaker.OpenedAt, (DateTimeOffset?)null);
        setters.SetProperty(breaker => breaker.NextHealthCheckAt, (DateTimeOffset?)null);
        setters.SetProperty(breaker => breaker.UpdatedAt, now);
    }

    private static void Reschedule(UpdateSettersBuilder<PosStoreBreaker> setters, DateTimeOffset next, DateTimeOffset now)
    {
        setters.SetProperty(breaker => breaker.NextHealthCheckAt, next);
        setters.SetProperty(breaker => breaker.UpdatedAt, now);
    }
}
