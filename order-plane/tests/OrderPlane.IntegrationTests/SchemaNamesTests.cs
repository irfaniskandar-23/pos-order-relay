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
        {
            "Orders",
            [
                "PK_Orders",
                "UQ_Orders_PlatformOrderId_Platform",
                "UQ_Orders_PosOrderId_PosCustomerId",
                "FK_Orders_PosCustomers_PosCustomerId",
                "FK_Orders_PosStores_PosStoreId",
                "DF_Orders_StatusChangedAt",
                "DF_Orders_AttemptCount",
                "DF_Orders_RerunCount",
                "DF_Orders_CreatedAt",
                "CK_Orders_Status",
                "CK_Orders_ReasonCode",
                "CK_Orders_NextTryAt",
                "CK_Orders_Completed",
                "CK_Orders_PosStore",
                "CK_Orders_AttemptCount",
                "CK_Orders_RerunCount",
                "CK_Orders_StatusChangedAt_Utc",
                "CK_Orders_NextTryAt_Utc",
                "CK_Orders_LeaseExpiresAt_Utc",
                "CK_Orders_CreatedAt_Utc",
                "IX_Orders_CreatedAt",
                "IX_Orders_InFlight",
                "IX_Orders_RequireSetup",
                "IX_Orders_PlatformShortOrderNumber",
            ]
        },
        {
            "OrderVersions",
            [
                "PK_OrderVersions",
                "FK_OrderVersions_Orders_OrderId",
                "UQ_OrderVersions_OrderId_Version",
                "UQ_OrderVersions_OrderId_PayloadHash",
                "DF_OrderVersions_CreatedAt",
                "CK_OrderVersions_Version",
                "CK_OrderVersions_IsEdit",
                "CK_OrderVersions_CreatedAt_Utc",
            ]
        },
        {
            "OutboxMessages",
            [
                "PK_OutboxMessages",
                "FK_OutboxMessages_Orders_OrderId",
                "DF_OutboxMessages_ScheduledAt",
                "DF_OutboxMessages_SendFailureCount",
                "DF_OutboxMessages_CreatedAt",
                "CK_OutboxMessages_ProcessingType",
                "CK_OutboxMessages_Body",
                "CK_OutboxMessages_SendFailureCount",
                "CK_OutboxMessages_ScheduledAt_Utc",
                "CK_OutboxMessages_SubmittedAt_Utc",
                "CK_OutboxMessages_CreatedAt_Utc",
                "IX_OutboxMessages_Unsent",
                "IX_OutboxMessages_OrderId",
            ]
        },
        {
            "ProcessingResults",
            [
                "PK_ProcessingResults",
                "FK_ProcessingResults_Orders_OrderId",
                "FK_ProcessingResults_OrderVersions_OrderId_Version",
                "DF_ProcessingResults_CreatedAt",
                "CK_ProcessingResults_PosCall",
                "CK_ProcessingResults_PosHttpResponseStatusCode",
                "CK_ProcessingResults_PosCallDurationMs",
                "CK_ProcessingResults_ResultStatus",
                "CK_ProcessingResults_ReasonCode",
                "CK_ProcessingResults_AttemptNumber",
                "CK_ProcessingResults_CreatedAt_Utc",
                "IX_ProcessingResults_OrderId",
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
