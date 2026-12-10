using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.Functions.Core.Recovery;

namespace OrderPlane.Functions.Adapters.Sql;

/// <summary>
/// The release's guarded updates (ADR-0003 §8, §9). It never commits: the unit of work does.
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
