using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Microsoft.Data.SqlClient;

/// <summary>
/// Maps a Grab store to a new POS store, with its breaker, of a customer the AppHost gives a POS key (M1.11a, M2 designs).
/// </summary>
internal static class TestStores
{
    /// <summary>
    /// The customer most tests use; the switch tests use their own, so a switch never touches another test.
    /// </summary>
    public const int DemoCustomer = 1042;

    /// <summary>
    /// <c>UPDLOCK, HOLDLOCK</c> keeps two tests from both adding the customer.
    /// <see href="https://learn.microsoft.com/sql/t-sql/queries/hints-transact-sql-table"/>
    /// </summary>
    private const string AddStore = """
        INSERT dbo.PosCustomers (PosCustomerId, Name)
        SELECT @customerId, N'Demo customer'
        WHERE NOT EXISTS (SELECT 1 FROM dbo.PosCustomers WITH (UPDLOCK, HOLDLOCK) WHERE PosCustomerId = @customerId);

        INSERT dbo.PosStores (PosStoreId, PosCustomerId, Name)
        VALUES (@posStoreId, @customerId, N'Test store');

        INSERT dbo.PlatformStores (Platform, PlatformStoreId, PosStoreId)
        VALUES ('grab', @storeId, @posStoreId);
        """;

    /// <summary>
    /// Adds a Grab store with its own ID, so no test sees another's store.
    /// </summary>
    public static async Task<string> AddAsync(DistributedApplication app, CancellationToken ct)
    {
        return await AddAsync(app, DemoCustomer, ct);
    }

    public static async Task<string> AddAsync(DistributedApplication app, int customerId, CancellationToken ct)
    {
        var posStoreId = Guid.NewGuid();
        return await AddAsync(app, customerId, posStoreId, ct);
    }

    /// <summary>
    /// Takes the POS store's ID, so a test can filter the portal's orders to its own store.
    /// </summary>
    public static async Task<string> AddAsync(DistributedApplication app, int customerId, Guid posStoreId, CancellationToken ct)
    {
        string storeId = $"T-{Guid.NewGuid():N}";
        string? connectionString = await app.GetConnectionStringAsync("relay", ct);

        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(ct);
        await using SqlCommand command = new(AddStore, connection);
        command.Parameters.AddWithValue("@storeId", storeId);
        command.Parameters.AddWithValue("@posStoreId", posStoreId);
        command.Parameters.AddWithValue("@customerId", customerId);
        await command.ExecuteNonQueryAsync(ct);

        return storeId;
    }
}
