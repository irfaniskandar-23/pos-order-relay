using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Data;
using Testcontainers.MsSql;
using Xunit;

[assembly: AssemblyFixture(typeof(OrderPlane.IntegrationTests.RelayDatabase))]

namespace OrderPlane.IntegrationTests;

// One throwaway SQL Server for the whole run, with the relay database built by the real migrations, as the
// integration tests' setup applies them (ADR-0026 §3). Tests share it, so each one makes its own rows with
// numbers no other test uses, and never deletes anything.
public sealed class RelayDatabase : IAsyncLifetime
{
    // The image Aspire runs on a laptop, so a run downloads one SQL Server image, not two.
    private readonly MsSqlContainer _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
    private string _connectionString = "";
    private int _lastNumber = 1000;

    public async ValueTask InitializeAsync()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        await _container.StartAsync(ct);
        _connectionString = new SqlConnectionStringBuilder(_container.GetConnectionString()) { InitialCatalog = "relay" }.ConnectionString;

        await using RelayDbContext db = NewContext();
        await db.Database.MigrateAsync(ct);
    }

    public RelayDbContext NewContext() =>
        new(new DbContextOptionsBuilder<RelayDbContext>().UseSqlServer(_connectionString).Options);

    // A number no other test has used, for POS customer and order numbers.
    public int NextNumber() => Interlocked.Increment(ref _lastNumber);

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();
}
