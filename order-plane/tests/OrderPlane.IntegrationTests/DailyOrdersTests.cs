using DemoData;
using GrabOrders;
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

    [Fact]
    public async Task The_order_check_passes_a_finished_day_and_names_each_problem()
    {
        DemoDayWindow window = DemoDay.WindowFor(new DateTimeOffset(2030, 7, 14, 6, 30, 0, TimeSpan.Zero));
        await using SqlConnection connection = new(database.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        DemoDaySeeder seeder = new(connection, window);
        await seeder.SeedAsync(TestContext.Current.CancellationToken);
        DemoOrder synced = DemoDay.Plan(window).First(order => order.Outcome == DemoOutcome.InPos && !order.IsEdited);
        DemoOrder edited = DemoDay.Plan(window).First(order => order.Outcome == DemoOutcome.InPos && order.IsEdited);
        DemoOrder failed = DemoDay.Plan(window).First(order => order.Outcome == DemoOutcome.Failed);
        DemoOrder stuck = DemoDay.Plan(window).First(order => order.Outcome == DemoOutcome.Stuck);

        SentDailyOrder[] finished =
        [
            new(synced.PlatformOrderId, "normal", "COMPLETED", 1),
            new(edited.PlatformOrderId, "edited", "COMPLETED", 2),
            new(failed.PlatformOrderId, "pos-error", "FAILED", null),
        ];
        SentDailyOrder[] unfinished =
        [
            new(edited.PlatformOrderId, "edited", "COMPLETED", 3),
            new(stuck.PlatformOrderId, "normal", "COMPLETED", 1),
            new("never-sent", "normal", "COMPLETED", 1),
        ];

        Assert.Empty(await OrderCheck.FindProblemsAsync(connection, finished, TestContext.Current.CancellationToken));
        IReadOnlyList<string> problems = await OrderCheck.FindProblemsAsync(connection, [.. finished, .. unfinished], TestContext.Current.CancellationToken);

        string[] expected =
        [
            $"{edited.PlatformOrderId} (edited): expected COMPLETED, found COMPLETED at version 2 instead of 3",
            $"{stuck.PlatformOrderId} (normal): expected COMPLETED, found QUEUED",
            "never-sent (normal): expected COMPLETED, found no order",
        ];
        Assert.Equal(expected.Order(), problems.Order());
    }

    [Theory]
    [InlineData("check-orders", "--record", "no-such-file.json")]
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
