using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Data;
using Xunit;

namespace OrderPlane.IntegrationTests;

// ADR-0021, data model tests: matching columns have one type and one collation in every table, so a join
// never needs a hidden conversion (CONVERT_IMPLICIT) that can stop an index being used. The groups are the
// data model's list (data-model.md, Keys and relationships). PlatformOrderId and the re-run number are matched
// only against the ops database's AuditEntries, which comes with the portal in M3.
public class MatchingColumnsTests(RelayDatabase database)
{
    public static TheoryData<string, string[]> MatchedValues => new()
    {
        { "our order ID", ["Orders.Id", "OrderVersions.OrderId", "OutboxMessages.OrderId", "ProcessingResults.OrderId"] },
        { "Platform", ["PlatformStores.Platform", "Orders.Platform"] },
        { "PlatformStoreId", ["PlatformStores.PlatformStoreId", "Orders.PlatformStoreId"] },
        { "PosStoreId", ["PosStores.PosStoreId", "PlatformStores.PosStoreId", "PosStoreBreakers.PosStoreId", "Orders.PosStoreId"] },
        { "PosCustomerId", ["PosCustomers.PosCustomerId", "PosStores.PosCustomerId", "Orders.PosCustomerId"] },
        { "version number", ["OrderVersions.Version", "Orders.SyncedVersion", "ProcessingResults.Version"] },
        { "order status", ["Orders.Status", "ProcessingResults.ResultStatus"] },
        { "reason code", ["Orders.ReasonCode", "ProcessingResults.ReasonCode"] },
    };

    [Theory]
    [MemberData(nameof(MatchedValues))]
    public async Task A_value_matched_across_tables_has_one_type_and_collation(string value, string[] columns)
    {
        await using RelayDbContext db = database.NewContext();
        List<ColumnType> types = await db.Database.SqlQuery<ColumnType>($"""
            SELECT t.name + '.' + c.name AS [Column], TYPE_NAME(c.user_type_id) AS TypeName,
                   c.max_length AS MaxLength, c.collation_name AS Collation
            FROM sys.columns c JOIN sys.tables t ON t.object_id = c.object_id
            WHERE t.schema_id = SCHEMA_ID('dbo')
            """).ToListAsync(TestContext.Current.CancellationToken);

        var matched = types.Where(type => columns.Contains(type.Column)).ToList();

        Assert.Equal(columns.Order(), matched.Select(type => type.Column).Order());
        string[] distinct = matched.Select(type => $"{type.TypeName}({type.MaxLength}) {type.Collation}").Distinct().ToArray();
        Assert.True(distinct.Length == 1, $"{value} has {distinct.Length} types: {string.Join(", ", distinct)}");
    }

    private sealed class ColumnType
    {
        public required string Column { get; init; }

        public required string TypeName { get; init; }

        public short MaxLength { get; init; }

        public string? Collation { get; init; }
    }
}
