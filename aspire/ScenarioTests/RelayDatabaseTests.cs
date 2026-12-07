using Aspire.Hosting.Testing;
using Microsoft.Data.SqlClient;
using Xunit;

/// <summary>
/// Under Aspire, the order plane builds its relay tables when it starts (ADR-0026 §3).
/// </summary>
public class RelayDatabaseTests(RunningSystem system)
{
    private const string TablesQuery = """
        SELECT name FROM sys.tables
        WHERE schema_id = SCHEMA_ID('dbo') AND name <> '__EFMigrationsHistory'
        """;

    [Fact]
    public async Task The_order_plane_starts_with_the_relay_tables()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string? connectionString = await system.App.GetConnectionStringAsync("relay", ct);

        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(ct);
        await using SqlCommand command = new(TablesQuery, connection);
        await using SqlDataReader reader = await command.ExecuteReaderAsync(ct);

        List<string> tables = [];
        while (await reader.ReadAsync(ct))
        {
            tables.Add(reader.GetString(0));
        }

        string[] expected = ["OrderVersions", "Orders", "OutboxMessages", "PlatformStores", "PosCustomers", "PosStoreBreakers", "PosStores", "ProcessingResults"];
        Assert.Equal(expected, tables.Order(StringComparer.Ordinal));
    }
}
