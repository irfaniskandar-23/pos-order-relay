using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Microsoft.Data.SqlClient;

/// <summary>
/// Maps a Grab store to a new POS store of customer 1042, the customer the AppHost gives a POS key (M1.11a design).
/// </summary>
internal static class TestStores
{
    /// <summary>
    /// <c>UPDLOCK, HOLDLOCK</c> keeps two tests from both adding the customer.
    /// <see href="https://learn.microsoft.com/sql/t-sql/queries/hints-transact-sql-table"/>
    /// </summary>
    private const string AddStore = """
        INSERT dbo.PosCustomers (PosCustomerId, Name)
        SELECT 1042, N'Demo customer'
        WHERE NOT EXISTS (SELECT 1 FROM dbo.PosCustomers WITH (UPDLOCK, HOLDLOCK) WHERE PosCustomerId = 1042);

        INSERT dbo.PosStores (PosStoreId, PosCustomerId, Name)
        VALUES (@posStoreId, 1042, N'Test store');

        INSERT dbo.PlatformStores (Platform, PlatformStoreId, PosStoreId)
        VALUES ('grab', @storeId, @posStoreId);
        """;

    /// <summary>
    /// Adds a Grab store with its own ID, so no test sees another's store.
    /// </summary>
    public static async Task<string> AddAsync(DistributedApplication app, CancellationToken ct)
    {
        string storeId = $"T-{Guid.NewGuid():N}";
        var posStoreId = Guid.NewGuid();
        string? connectionString = await app.GetConnectionStringAsync("relay", ct);

        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(ct);
        await using SqlCommand command = new(AddStore, connection);
        command.Parameters.AddWithValue("@storeId", storeId);
        command.Parameters.AddWithValue("@posStoreId", posStoreId);
        await command.ExecuteNonQueryAsync(ct);

        return storeId;
    }
}
