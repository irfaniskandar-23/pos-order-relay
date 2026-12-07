using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace OrderPlane.Functions.Adapters.Sql;

/// <summary>
/// Lets the EF tools build the model without starting the Functions host. The deploy's migration bundle
/// also uses it, so it retries while a free database wakes (ADR-0008).
/// <see href="https://learn.microsoft.com/ef/core/cli/dbcontext-creation#from-a-design-time-factory"/>
/// </summary>
public sealed class RelayDesignTimeFactory : IDesignTimeDbContextFactory<RelayDbContext>
{
    public RelayDbContext CreateDbContext(string[] args)
    {
        DbContextOptions<RelayDbContext> options = new DbContextOptionsBuilder<RelayDbContext>()
            .UseSqlServer("Server=design-time-only", RetryWhileWaking)
            .Options;

        return new RelayDbContext(options);
    }

    private static void RetryWhileWaking(SqlServerDbContextOptionsBuilder sql)
    {
        sql.EnableRetryOnFailure();
    }
}
