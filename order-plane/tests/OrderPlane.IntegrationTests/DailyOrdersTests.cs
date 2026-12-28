using DemoData;
using Microsoft.Data.SqlClient;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// The daily orders' database steps. In the demo day's collection, because both set up the same stores.
/// </summary>
[Collection(ParkedOrders.Name)]
public sealed class DailyOrdersTests(RelayDatabase database)
{
    private const int Done = 0;

    private const int Misused = 2;

    /// <summary>
    /// The new merchants' stores as customer|stores.
    /// </summary>
    private const string NewMerchants = """
        SELECT CONCAT(s.PosCustomerId, '|', COUNT(*))
        FROM   dbo.PosStores s
        JOIN   dbo.PlatformStores p ON p.PosStoreId = s.PosStoreId
        WHERE  s.PosCustomerId BETWEEN 1045 AND 1051
        GROUP  BY s.PosCustomerId
        ORDER  BY s.PosCustomerId
        """;

    [Fact]
    public async Task The_storage_check_reads_the_databases_size_and_passes_with_room()
    {
        await using SqlConnection connection = new(database.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);

        StorageUse storage = await StorageUse.ReadAsync(connection, TestContext.Current.CancellationToken);

        Assert.InRange(storage.UsedBytes, 1024 * 1024, StorageUse.StopAtBytes);
        Assert.True(storage.HasRoom);
        Assert.Equal(Done, await RunAsync("check-storage"));
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public void Storage_has_room_only_below_the_limit(long bytesPastLimit, bool expected)
    {
        StorageUse storage = new(StorageUse.StopAtBytes + bytesPastLimit);

        Assert.Equal(expected, storage.HasRoom);
    }

    [Fact]
    public async Task Adding_stores_twice_sets_each_one_up_once()
    {
        string[] expected = ["1045|5", "1046|6", "1047|7", "1048|8", "1049|9", "1050|10", "1051|5"];

        Assert.Equal(Done, await RunAsync("add-stores", "--first-day", "2020-01-01"));
        Assert.Equal(expected, await database.ReadTextAsync(NewMerchants, ""));

        Assert.Equal(Done, await RunAsync("add-stores", "--first-day", "2020-01-01"));
        Assert.Equal(expected, await database.ReadTextAsync(NewMerchants, ""));
    }

    [Theory]
    [InlineData("add-stores")]
    [InlineData("add-stores", "--first-day", "04/01/2027")]
    [InlineData("chek-storage")]
    public async Task A_mistyped_command_is_refused(params string[] command)
    {
        Assert.Equal(Misused, await RunAsync(command));
    }

    private Task<int> RunAsync(params string[] command)
    {
        string[] args = [.. command, "--connection", database.ConnectionString];
        return Commands.RunAsync(args, TextWriter.Null, TextWriter.Null);
    }
}
