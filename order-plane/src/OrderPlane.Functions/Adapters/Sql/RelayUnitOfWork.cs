using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OrderPlane.Functions.Core.Ports;

namespace OrderPlane.Functions.Adapters.Sql;

/// <summary>
/// One transaction inside the retrying execution strategy, so a transient failure replays the whole unit (ADR-0026 §2).
/// <see href="https://learn.microsoft.com/ef/core/miscellaneous/connection-resiliency#execution-strategies-and-transactions"/>
/// </summary>
public sealed class RelayUnitOfWork(RelayDbContext context) : IUnitOfWork
{
    public async Task RunInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        IExecutionStrategy strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(attempt => RunOnceAsync(work, attempt), cancellationToken);
    }

    /// <summary>
    /// A replay starts clean: rows the failed attempt was tracking would otherwise be inserted twice.
    /// </summary>
    private async Task RunOnceAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        context.ChangeTracker.Clear();

        await using IDbContextTransaction transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await work(cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
