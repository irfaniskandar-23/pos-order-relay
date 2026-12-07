using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Adapters.Sql;
using Xunit;

namespace OrderPlane.UnitTests.Sql;

/// <summary>
/// The EF model and its migrations are the one definition of the relay database (ADR-0026 §3).
/// </summary>
public sealed class MigrationsTests
{
    [Fact]
    public void The_model_has_no_changes_missing_from_a_migration()
    {
        using RelayDbContext context = new RelayDesignTimeFactory().CreateDbContext([]);

        Assert.False(context.Database.HasPendingModelChanges());
    }
}
