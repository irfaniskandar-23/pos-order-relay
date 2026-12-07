using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// A value matched across tables has one type and one collation everywhere (ADR-0021, data model: keys).
/// </summary>
public sealed class MatchingColumnsTests(RelayDatabase database)
{
    private const string ColumnQuery = """
        SELECT CONCAT(t.name, '(', c.max_length, ',', c.precision, ',', c.scale, ') ', c.collation_name)
        FROM sys.columns c
        JOIN sys.types t ON t.user_type_id = c.user_type_id
        WHERE c.object_id = OBJECT_ID('dbo.' + @table) AND c.name = @column
        """;

    public static TheoryData<string, string[]> Values { get; } = new()
    {
        { "PosCustomerId", ["PosCustomers.PosCustomerId", "PosStores.PosCustomerId"] },
        { "PosStoreId", ["PosStores.PosStoreId", "PlatformStores.PosStoreId", "PosStoreBreakers.PosStoreId"] },
    };

    [Theory]
    [MemberData(nameof(Values))]
    public async Task A_matched_value_has_one_type_everywhere(string value, string[] columns)
    {
        List<string> types = [];
        foreach (string column in columns)
        {
            string[] parts = column.Split('.');
            List<string> found = await database.ReadTextAsync(ColumnQuery, parts[0], parts[1]);
            Assert.True(found.Count == 1, $"{column} doesn't exist.");
            types.Add(found[0]);
        }

        Assert.True(types.Distinct().Count() == 1, $"{value} differs: {string.Join(", ", types)}");
    }
}
