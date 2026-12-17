using OpsPortal.Api.Repositories;

namespace OpsPortal.ApiTests;

/// <summary>Keeps audit entries in memory, or fails to write them when told to.</summary>
internal sealed class FakeAuditRepository : IAuditRepository
{
    public List<AuditEntry> Entries { get; } = [];

    public bool FailWrites { get; init; }

    public int Reads { get; private set; }

    public Task AddEntriesAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken)
    {
        if (FailWrites)
        {
            throw new InvalidOperationException("The ops database is unreachable.");
        }

        Entries.AddRange(entries);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<AuditEntry>> GetOrderEntriesAsync(string platform, string platformOrderId, CancellationToken cancellationToken)
    {
        Reads++;
        IReadOnlyList<AuditEntry> found = Entries
            .Where(entry => entry.Platform == platform && entry.PlatformOrderId == platformOrderId)
            .ToList();

        return Task.FromResult(found);
    }
}
