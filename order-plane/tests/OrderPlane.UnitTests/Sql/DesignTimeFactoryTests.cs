using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using OrderPlane.Functions.Adapters.Sql;
using Xunit;

namespace OrderPlane.UnitTests.Sql;

/// <summary>
/// The deploy's migration bundle builds its context here, and a free database fails its first connection while it wakes (ADR-0008).
/// </summary>
public sealed class DesignTimeFactoryTests
{
    [Fact]
    public void The_bundle_retries_while_the_database_wakes()
    {
        using RelayDbContext context = new RelayDesignTimeFactory().CreateDbContext([]);

        IExecutionStrategy strategy = context.Database.CreateExecutionStrategy();

        Assert.IsType<SqlServerRetryingExecutionStrategy>(strategy);
    }
}
