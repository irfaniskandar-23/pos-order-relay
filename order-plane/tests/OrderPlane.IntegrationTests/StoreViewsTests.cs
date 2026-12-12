using Microsoft.Data.SqlClient;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Adapters.Sql.Tables;
using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// The portal's merchant and store lists: schema bound, and reading the right rows (data model, ops schema).
/// </summary>
public sealed class StoreViewsTests(RelayDatabase database)
{
    private const string SchemaBoundQuery = """
        SELECT CAST(is_schema_bound AS varchar(1)) FROM sys.sql_modules
        WHERE object_id = OBJECT_ID('ops.' + @table)
        """;

    private static readonly DateTimeOffset _now = new(2026, 12, 12, 5, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("Stores")]
    [InlineData("StoresWaitingForSetup")]
    public async Task The_view_is_schema_bound(string view)
    {
        List<string> found = await database.ReadTextAsync(SchemaBoundQuery, view);

        Assert.Equal(["1"], found);
    }

    [Fact]
    public async Task A_store_is_listed_with_its_merchant()
    {
        int posCustomerId = Random.Shared.Next(100_000, int.MaxValue);
        var posStoreId = Guid.NewGuid();
        await using (RelayDbContext context = database.CreateContext())
        {
            context.PosCustomers.Add(new PosCustomer { PosCustomerId = posCustomerId, Name = "Iskandar Chicken Wings" });
            context.PosStores.Add(new PosStore { PosStoreId = posStoreId, PosCustomerId = posCustomerId, Name = "Demo Store KL" });
            await context.SaveChangesAsync(Ct);
        }

        string? row = await ReadRowAsync(
            $"SELECT CONCAT(PosCustomerId, '|', MerchantName, '|', StoreName) FROM ops.Stores WHERE PosStoreId = '{posStoreId}'");

        Assert.Equal($"{posCustomerId}|Iskandar Chicken Wings|Demo Store KL", row);
    }

    [Fact]
    public async Task A_parked_order_with_no_store_lists_its_platform_store_once()
    {
        string platformStoreId = NewPlatformStoreId();
        await AddParkedOrderAsync(platformStoreId, null, null);
        await AddParkedOrderAsync(platformStoreId, null, null);

        string? count = await ReadRowAsync(
            $"SELECT CAST(COUNT(*) AS varchar(10)) FROM ops.StoresWaitingForSetup WHERE Platform = 'grab' AND PlatformStoreId = '{platformStoreId}'");

        Assert.Equal("1", count);
    }

    [Fact]
    public async Task A_parked_order_whose_store_is_known_is_not_listed()
    {
        int posCustomerId = Random.Shared.Next(100_000, int.MaxValue);
        var posStoreId = Guid.NewGuid();
        await using (RelayDbContext context = database.CreateContext())
        {
            context.PosCustomers.Add(new PosCustomer { PosCustomerId = posCustomerId, Name = "Test customer" });
            context.PosStores.Add(new PosStore { PosStoreId = posStoreId, PosCustomerId = posCustomerId, Name = "Test store" });
            await context.SaveChangesAsync(Ct);
        }

        string platformStoreId = NewPlatformStoreId();
        await AddParkedOrderAsync(platformStoreId, posCustomerId, posStoreId);

        string? count = await ReadRowAsync(
            $"SELECT CAST(COUNT(*) AS varchar(10)) FROM ops.StoresWaitingForSetup WHERE PlatformStoreId = '{platformStoreId}'");

        Assert.Equal("0", count);
    }

    private static string NewPlatformStoreId()
    {
        return Guid.NewGuid().ToString("N")[..20];
    }

    /// <summary>A REQUIRE_SETUP order: with no store when the store isn't set up, or with one when its POS key is missing.</summary>
    private async Task AddParkedOrderAsync(string platformStoreId, int? posCustomerId, Guid? posStoreId)
    {
        Order order = new()
        {
            Platform = "grab",
            PlatformOrderId = Guid.NewGuid().ToString("N"),
            PlatformStoreId = platformStoreId,
            Status = OrderStatus.RequireSetup,
            ReasonCode = ReasonCodes.StoreNotSetUp,
            StatusChangedAt = _now,
            CreatedAt = _now,
        };
        if (posStoreId is not null)
        {
            order.PosCustomerId = posCustomerId;
            order.PosStoreId = posStoreId;
            order.ReasonCode = ReasonCodes.PosKeyMissing;
        }

        await using RelayDbContext context = database.CreateContext();
        context.Orders.Add(order);
        await context.SaveChangesAsync(Ct);
    }

    private async Task<string?> ReadRowAsync(string sql)
    {
        await using SqlConnection connection = new(database.ConnectionString);
        await connection.OpenAsync(Ct);

        await using SqlCommand command = new(sql, connection);
        object? value = await command.ExecuteScalarAsync(Ct);

        return value as string;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
