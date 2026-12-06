using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace OrderPlane.Functions.Data;

// How dotnet ef makes the DbContext, so it never starts the Functions host. Learn recommends a design-time
// factory for projects the tools can't run, Functions among them:
// https://learn.microsoft.com/ef/core/cli/dbcontext-creation#from-a-design-time-factory
// Adding a migration and building a bundle never connect, so no real connection string is needed here.
// A bundle is given one when it runs (ADR-0026 §3).
internal sealed class RelayDesignTimeFactory : IDesignTimeDbContextFactory<RelayDbContext>
{
    public RelayDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<RelayDbContext>().UseSqlServer("Server=design-time-only").Options);
}
