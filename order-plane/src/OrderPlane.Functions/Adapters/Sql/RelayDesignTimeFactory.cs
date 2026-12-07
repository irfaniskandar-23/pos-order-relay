using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace OrderPlane.Functions.Adapters.Sql;

/// <summary>
/// Lets the EF tools build the model without starting the Functions host. It never connects.
/// <see href="https://learn.microsoft.com/ef/core/cli/dbcontext-creation#from-a-design-time-factory"/>
/// </summary>
public sealed class RelayDesignTimeFactory : IDesignTimeDbContextFactory<RelayDbContext>
{
    public RelayDbContext CreateDbContext(string[] args)
    {
        DbContextOptions<RelayDbContext> options = new DbContextOptionsBuilder<RelayDbContext>()
            .UseSqlServer("Server=design-time-only")
            .Options;

        return new RelayDbContext(options);
    }
}
