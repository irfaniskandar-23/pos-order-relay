using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Core.Admin;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.Functions.Core.Rules;

namespace OrderPlane.Functions.Adapters.Sql;

/// <summary>
/// The re-run's guarded update: the status check and the change are one statement, so two re-runs can't both win.
/// </summary>
public sealed class RerunRepository(RelayDbContext context) : IRerunRepository
{
    public async Task<RerunOrder?> QueueForRerunAsync(RerunTarget target, DateTimeOffset now, CancellationToken cancellationToken)
    {
        List<RerunRow> rows = await context.Database
            .SqlQuery<RerunRow>($"""
                UPDATE dbo.Orders
                SET Status = 'QUEUED',
                    ReasonCode = NULL,
                    AttemptCount = 0,
                    NextTryAt = NULL,
                    StatusChangedAt = {now},
                    RerunCount = RerunCount + 1
                OUTPUT inserted.Id, inserted.RerunCount, inserted.PlatformShortOrderNumber
                WHERE PlatformOrderId = {target.PlatformOrderId}
                  AND Platform = {target.Platform}
                  AND Status IN ('FAILED', 'REJECTED')
                """)
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return null;
        }

        RerunRow row = rows[0];
        return new RerunOrder(row.Id, row.RerunCount, row.PlatformShortOrderNumber);
    }

    /// <summary>
    /// The status as the data model writes it, such as <c>REQUIRE_SETUP</c>, because support reads it.
    /// </summary>
    public async Task<string?> FindStatusAsync(RerunTarget target, CancellationToken cancellationToken)
    {
        List<OrderStatus> statuses = await context.Orders
            .Where(order => order.PlatformOrderId == target.PlatformOrderId && order.Platform == target.Platform)
            .Select(order => order.Status)
            .ToListAsync(cancellationToken);

        if (statuses.Count == 0)
        {
            return null;
        }

        return CodeConverter<OrderStatus>.ToCode(statuses[0]);
    }

    /// <summary>
    /// The columns the re-run's <c>OUTPUT</c> returns; the names must match.
    /// </summary>
    private sealed class RerunRow
    {
        public long Id { get; set; }

        public short RerunCount { get; set; }

        public string? PlatformShortOrderNumber { get; set; }
    }
}
