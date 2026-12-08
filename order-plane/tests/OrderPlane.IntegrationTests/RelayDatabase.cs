using Microsoft.Data.SqlClient;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Networks;
using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.IntegrationTests;
using Testcontainers.MsSql;
using Xunit;

[assembly: AssemblyFixture(typeof(RelayDatabase))]

namespace OrderPlane.IntegrationTests;

/// <summary>
/// One throwaway SQL Server, built by the same migrations as live (ADR-0026 §3), shared by every test and the Service Bus emulator.
/// </summary>
public sealed class RelayDatabase : IAsyncLifetime
{
    private const string Image = "mcr.microsoft.com/mssql/server:2022-latest";
    private const string DatabaseName = "relay";

    public const string NetworkAlias = "relay-sql";

    public INetwork Network { get; } = new NetworkBuilder().Build();

    public MsSqlContainer Container { get; }

    public RelayDatabase()
    {
        Container = new MsSqlBuilder(Image)
            .WithNetwork(Network)
            .WithNetworkAliases(NetworkAlias)
            .Build();
    }

    public string ConnectionString { get; private set; } = "";

    public async ValueTask InitializeAsync()
    {
        await Container.StartAsync();

        SqlConnectionStringBuilder connection = new(Container.GetConnectionString())
        {
            InitialCatalog = DatabaseName,
        };
        ConnectionString = connection.ConnectionString;

        await using RelayDbContext context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public RelayDbContext CreateContext()
    {
        DbContextOptions<RelayDbContext> options = new DbContextOptionsBuilder<RelayDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        return new RelayDbContext(options);
    }

    /// <summary>
    /// Runs a query whose first column is text, with <c>@table</c> and <c>@column</c> as optional parameters.
    /// </summary>
    public async Task<List<string>> ReadTextAsync(string sql, string table, string column = "")
    {
        await using SqlConnection connection = new(ConnectionString);
        await connection.OpenAsync();

        await using SqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("@table", table);
        command.Parameters.AddWithValue("@column", column);

        await using SqlDataReader reader = await command.ExecuteReaderAsync();
        List<string> values = [];
        while (await reader.ReadAsync())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }

    public async Task<string> ReadCheckAsync(string name)
    {
        await using SqlConnection connection = new(ConnectionString);
        await connection.OpenAsync();

        await using SqlCommand command = new("SELECT definition FROM sys.check_constraints WHERE name = @name", connection);
        command.Parameters.AddWithValue("@name", name);

        object? definition = await command.ExecuteScalarAsync();
        return (string)definition!;
    }

    public async ValueTask DisposeAsync()
    {
        await Container.DisposeAsync();
        await Network.DisposeAsync();
    }
}
