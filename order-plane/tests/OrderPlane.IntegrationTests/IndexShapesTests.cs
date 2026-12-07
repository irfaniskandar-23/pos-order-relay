using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// Each index has the data model's keys, included columns and filter, not only its name (data model: indexes).
/// </summary>
public sealed class IndexShapesTests(RelayDatabase database)
{
    private const string ShapeQuery = """
        SELECT CONCAT(
            CASE WHEN i.is_unique = 1 THEN 'unique ' ELSE '' END,
            (SELECT STRING_AGG(c.name, ',') WITHIN GROUP (ORDER BY ic.key_ordinal)
             FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
             WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 0),
            ' | ',
            (SELECT STRING_AGG(c.name, ',') WITHIN GROUP (ORDER BY c.name)
             FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
             WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 1),
            ' | ',
            i.filter_definition)
        FROM sys.indexes i
        WHERE i.object_id = OBJECT_ID('dbo.' + @table) AND i.name = @column
        """;

    public static TheoryData<string, string, string> Indexes { get; } = new()
    {
        { "Orders", "UQ_Orders_PlatformOrderId_Platform", "unique PlatformOrderId,Platform |  | " },
        { "Orders", "UQ_Orders_PosOrderId_PosCustomerId", "unique PosOrderId,PosCustomerId |  | ([PosOrderId] IS NOT NULL)" },
        { "Orders", "IX_Orders_CreatedAt", "CreatedAt | NextTryAt,Platform,PlatformStoreId,PosCustomerId,PosStoreId,ReasonCode,Status,StatusChangedAt | " },
        { "Orders", "IX_Orders_InFlight", "Status,StatusChangedAt | NextTryAt | ([Status] IN ('RECEIVED', 'QUEUED', 'RETRY_SCHEDULED'))" },
        { "Orders", "IX_Orders_RequireSetup", "Platform,PlatformStoreId | PosCustomerId,PosStoreId | ([Status]='REQUIRE_SETUP')" },
        { "Orders", "IX_Orders_PlatformShortOrderNumber", "PlatformShortOrderNumber,CreatedAt |  | " },
        { "OrderVersions", "UQ_OrderVersions_OrderId_Version", "unique OrderId,Version |  | " },
        { "OrderVersions", "UQ_OrderVersions_OrderId_PayloadHash", "unique OrderId,PayloadHash |  | " },
        { "OutboxMessages", "IX_OutboxMessages_Unsent", "Id |  | ([SubmittedAt] IS NULL)" },
        { "OutboxMessages", "IX_OutboxMessages_OrderId", "OrderId |  | " },
        { "ProcessingResults", "IX_ProcessingResults_OrderId", "OrderId |  | " },
        { "PlatformStores", "UQ_PlatformStores_Platform_PlatformStoreId", "unique Platform,PlatformStoreId |  | " },
        { "PlatformStores", "IX_PlatformStores_PosStoreId", "PosStoreId |  | " },
        { "PosStores", "IX_PosStores_PosCustomerId", "PosCustomerId |  | " },
    };

    [Theory]
    [MemberData(nameof(Indexes))]
    public async Task An_index_has_the_data_models_shape(string table, string index, string shape)
    {
        List<string> found = await database.ReadTextAsync(ShapeQuery, table, index);

        Assert.Equal([shape], found);
    }
}
