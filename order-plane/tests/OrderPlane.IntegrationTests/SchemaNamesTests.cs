using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// Each table has exactly the constraint and index names the data model gives it, and no others.
/// </summary>
public sealed class SchemaNamesTests(RelayDatabase database)
{
    private const string NamesQuery = """
        SELECT name FROM sys.objects
        WHERE parent_object_id = OBJECT_ID('dbo.' + @table) AND type IN ('PK','UQ','F','C','D')
        UNION
        SELECT name FROM sys.indexes
        WHERE object_id = OBJECT_ID('dbo.' + @table) AND name IS NOT NULL
        """;

    public static TheoryData<string, string[]> Tables { get; } = new()
    {
        {
            "PosCustomers",
            [
                "PK_PosCustomers",
                "UQ_PosCustomers_PosCustomerId",
                "DF_PosCustomers_CreatedAt",
                "DF_PosCustomers_UpdatedAt",
                "CK_PosCustomers_CreatedAt_Utc",
                "CK_PosCustomers_UpdatedAt_Utc",
            ]
        },
        {
            "PosStores",
            [
                "PK_PosStores",
                "UQ_PosStores_PosStoreId",
                "FK_PosStores_PosCustomers_PosCustomerId",
                "DF_PosStores_CreatedAt",
                "DF_PosStores_UpdatedAt",
                "CK_PosStores_CreatedAt_Utc",
                "CK_PosStores_UpdatedAt_Utc",
                "IX_PosStores_PosCustomerId",
            ]
        },
        {
            "PlatformStores",
            [
                "PK_PlatformStores",
                "UQ_PlatformStores_Platform_PlatformStoreId",
                "FK_PlatformStores_PosStores_PosStoreId",
                "DF_PlatformStores_CreatedAt",
                "DF_PlatformStores_UpdatedAt",
                "CK_PlatformStores_CreatedAt_Utc",
                "CK_PlatformStores_UpdatedAt_Utc",
                "IX_PlatformStores_PosStoreId",
            ]
        },
        {
            "PosStoreBreakers",
            [
                "PK_PosStoreBreakers",
                "UQ_PosStoreBreakers_PosStoreId",
                "FK_PosStoreBreakers_PosStores_PosStoreId",
                "DF_PosStoreBreakers_IsOpen",
                "DF_PosStoreBreakers_ConsecutiveFailureCount",
                "DF_PosStoreBreakers_CreatedAt",
                "DF_PosStoreBreakers_UpdatedAt",
                "CK_PosStoreBreakers_ConsecutiveFailureCount",
                "CK_PosStoreBreakers_IsOpen",
                "CK_PosStoreBreakers_OpenedAt_Utc",
                "CK_PosStoreBreakers_NextHealthCheckAt_Utc",
                "CK_PosStoreBreakers_CreatedAt_Utc",
                "CK_PosStoreBreakers_UpdatedAt_Utc",
            ]
        },
    };

    [Theory]
    [MemberData(nameof(Tables))]
    public async Task A_table_has_exactly_the_data_models_names(string table, string[] names)
    {
        List<string> found = await database.ReadTextAsync(NamesQuery, table);

        string[] expected = [.. names.Order(StringComparer.Ordinal)];
        string[] actual = [.. found.Order(StringComparer.Ordinal)];
        Assert.Equal(expected, actual);
    }
}
