namespace OpsPortal.Api.Repositories;

/// <summary>The ops database's audit log: the portal may only add entries and read them (data model, Databases).</summary>
public interface IAuditRepository
{
    Task AddEntriesAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken);

    /// <summary>The order's re-run entries, oldest first.</summary>
    Task<IReadOnlyList<AuditEntry>> GetOrderEntriesAsync(string platform, string platformOrderId, CancellationToken cancellationToken);
}
