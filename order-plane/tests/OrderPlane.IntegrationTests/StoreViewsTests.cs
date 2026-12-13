using Microsoft.Data.SqlClient;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Adapters.Sql.Tables;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// The portal's merchant and store list: schema bound, and reading the right rows (data model, ops schema).
/// </summary>
public sealed class StoreViewsTests(RelayDatabase database)
{
    private const string SchemaBoundQuery = """
        SELECT CAST(is_schema_bound AS varchar(1)) FROM sys.sql_modules
        WHERE object_id = OBJECT_ID('ops.' + @table)
        """;

    [Theory]
    [InlineData("Stores")]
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
