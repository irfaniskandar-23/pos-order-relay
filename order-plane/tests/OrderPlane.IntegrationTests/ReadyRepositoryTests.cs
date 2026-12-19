using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Adapters.Sql;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// The warm-up's question: a database that answers says so, and one that can't be reached says no instead of throwing.
/// </summary>
public sealed class ReadyRepositoryTests(RelayDatabase database)
{
    /// <summary>
    /// Port 1 on this machine has no SQL Server, so the connection fails at once.
    /// </summary>
    private const string NowhereConnection = "Server=tcp:127.0.0.1,1;Database=relay;User Id=sa;Password=none;Encrypt=False;Connect Timeout=2";

    [Fact]
    public async Task A_running_database_answers()
    {
        await using RelayDbContext context = database.CreateContext();
        ReadyRepository repository = new(context);

        bool answering = await repository.IsDatabaseAnsweringAsync(TestContext.Current.CancellationToken);

        Assert.True(answering);
    }

    [Fact]
    public async Task A_database_that_cant_be_reached_doesnt_answer()
    {
        DbContextOptions<RelayDbContext> options = new DbContextOptionsBuilder<RelayDbContext>()
            .UseSqlServer(NowhereConnection)
            .Options;
        await using RelayDbContext context = new(options);
        ReadyRepository repository = new(context);

        bool answering = await repository.IsDatabaseAnsweringAsync(TestContext.Current.CancellationToken);

        Assert.False(answering);
    }
}
