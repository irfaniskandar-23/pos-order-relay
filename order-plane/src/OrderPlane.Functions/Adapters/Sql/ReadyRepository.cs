using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Core.Ports;

namespace OrderPlane.Functions.Adapters.Sql;

/// <summary>
/// The connection string's long timeout lets a paused database finish waking (ADR-0008).
/// </summary>
public sealed class ReadyRepository(RelayDbContext context) : IReadyRepository
{
    public async Task<bool> IsDatabaseAnsweringAsync(CancellationToken cancellationToken)
    {
        return await context.Database.CanConnectAsync(cancellationToken);
    }
}
