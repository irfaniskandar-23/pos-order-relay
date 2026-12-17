using Microsoft.EntityFrameworkCore;

namespace OpsPortal.Api.Repositories;

/// <summary>The only repository that writes, and it only inserts (ADR-0014 §6).</summary>
public sealed class AuditRepository(OpsDbContext context) : IAuditRepository
{
    public async Task AddEntriesAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken)
    {
        context.AuditEntries.AddRange(entries);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AuditEntry>> GetOrderEntriesAsync(string platform, string platformOrderId, CancellationToken cancellationToken)
    {
        List<AuditEntry> entries = await context.AuditEntries
            .AsNoTracking()
            .Where(entry => entry.PlatformOrderId == platformOrderId && entry.Platform == platform)
            .OrderBy(entry => entry.Id)
            .ToListAsync(cancellationToken);

        return entries;
    }
}
