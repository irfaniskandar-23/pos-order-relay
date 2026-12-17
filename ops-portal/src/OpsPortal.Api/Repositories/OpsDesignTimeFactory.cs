using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace OpsPortal.Api.Repositories;

/// <summary>
/// Lets the EF tools and the deploy's migration bundle build the model without starting the app; it retries while a free database wakes.
/// <see href="https://learn.microsoft.com/ef/core/cli/dbcontext-creation#from-a-design-time-factory"/>
/// </summary>
public sealed class OpsDesignTimeFactory : IDesignTimeDbContextFactory<OpsDbContext>
{
    public OpsDbContext CreateDbContext(string[] args)
    {
        DbContextOptions<OpsDbContext> options = new DbContextOptionsBuilder<OpsDbContext>()
            .UseSqlServer("Server=design-time-only", RetryWhileWaking)
            .Options;

        return new OpsDbContext(options);
    }

    private static void RetryWhileWaking(SqlServerDbContextOptionsBuilder sql)
    {
        sql.EnableRetryOnFailure();
    }
}
