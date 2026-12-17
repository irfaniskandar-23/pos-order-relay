using DemoData;
using Microsoft.Data.SqlClient;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// The seeded demo day shows every status and the lunchtime incident, and a regenerate replaces it (M5 design).
/// </summary>
[Collection(ParkedOrders.Name)]
public sealed class DemoDayTests(RelayDatabase database)
{
    /// <summary>
    /// 14:30 in Malaysia, on a day after every other test's orders.
    /// </summary>
    private static readonly DateTimeOffset _afternoon = new(2030, 6, 14, 6, 30, 0, TimeSpan.Zero);

    /// <summary>
    /// 08:30 in Malaysia, so the day seeded is the one before.
    /// </summary>
    private static readonly DateTimeOffset _earlyMorning = new(2030, 6, 21, 0, 30, 0, TimeSpan.Zero);

    /// <summary>
    /// The day's orders as status|reason|stuck|store, read through the portal's own list.
    /// </summary>
    private const string DayOrders = """
        SELECT CONCAT(Status, '|', ReasonCode, '|', CAST(IsStuck AS int), '|', StoreName)
        FROM   ops.OrderList(@table, 600, 600)
        WHERE  PlatformOrderId LIKE @column
        """;

    [Fact]
    public async Task Seeding_a_day_gives_every_status_the_page_shows()
    {
        DemoDayWindow window = await SeedAsync(_afternoon);

        List<string> orders = await DayOrdersAsync(window);

        Assert.Equal(DemoDay.IncidentOrders, Count(orders, "FAILED|POS_ERROR|0|"));
        Assert.Equal(DemoDay.RejectedOrders, Count(orders, "REJECTED|POS_REJECTED|0|Nasi Lemak Bonda Subang"));
        Assert.Equal(DemoDay.WaitingForSetupOrders, Count(orders, "REQUIRE_SETUP|STORE_NOT_SET_UP|0|"));
        Assert.Equal(DemoDay.RetryingOrders, Count(orders, "RETRY_SCHEDULED|POS_ERROR|0|Kopi Kita Mid Valley"));
        Assert.Equal(DemoDay.StuckOrders, Count(orders, "QUEUED||1|Roti Corner Petaling Jaya"));
        Assert.True(Count(orders, "COMPLETED||0|") > 20, $"Only {Count(orders, "COMPLETED||0|")} orders in POS.");
    }

    [Fact]
    public async Task The_incident_is_one_reason_at_one_store_over_lunch()
    {
        DemoDayWindow window = await SeedAsync(_afternoon);

        List<string> failed = await database.ReadTextAsync(
            """
            SELECT CONCAT(StoreName, '|', ReasonCode, '|', FORMAT(SWITCHOFFSET(CreatedAt, '+08:00'), 'HH:mm'))
            FROM   ops.OrderList(@table, 600, 600)
            WHERE  PlatformOrderId LIKE @column AND Status = 'FAILED'
            """,
            Time(_afternoon),
            OrderIdsOf(window));

        Assert.Equal(DemoDay.IncidentOrders, failed.Count);
        foreach (string order in failed)
        {
            string[] parts = order.Split('|');
            Assert.Equal("Kopi Kita Bangsar", parts[0]);
            Assert.Equal("POS_ERROR", parts[1]);
            Assert.InRange(parts[2], "12:10", "12:40");
        }
    }

    [Fact]
    public async Task A_second_run_replaces_the_day_instead_of_adding_to_it()
    {
        DemoDayWindow window = await SeedAsync(_afternoon);
        int planned = DemoDay.Plan(window).Count;

        await SeedAsync(_afternoon);

        List<string> orders = await DayOrdersAsync(window);
        Assert.Equal(planned, orders.Count);
        List<string> merchants = await database.ReadTextAsync(
            "SELECT CAST(COUNT(*) AS varchar(10)) FROM dbo.PosCustomers WHERE PosCustomerId IN (1042, 1043, 1044) ",
            "");
        Assert.Equal(["3"], merchants);
    }

    [Fact]
    public async Task Before_nine_the_whole_previous_day_is_seeded_without_live_moments()
    {
        DemoDayWindow window = await SeedAsync(_earlyMorning);

        List<string> orders = await DayOrdersAsync(window);

        Assert.Equal(new DateOnly(2030, 6, 20), window.Day);
        Assert.Equal(0, Count(orders, "RETRY_SCHEDULED|"));
        Assert.Equal(0, Count(orders, "QUEUED|"));
        Assert.Equal(DemoDay.IncidentOrders, Count(orders, "FAILED|POS_ERROR|0|"));
    }

    [Fact]
    public async Task Every_seeded_payload_and_message_is_json()
    {
        DemoDayWindow window = await SeedAsync(_afternoon);

        List<string> notJson = await database.ReadTextAsync(
            """
            SELECT o.PlatformOrderId
            FROM   dbo.Orders o
            JOIN   dbo.OrderVersions v ON v.OrderId = o.Id
            WHERE  o.PlatformOrderId LIKE @column AND ISJSON(v.RawPayload) = 0
            """,
            "",
            OrderIdsOf(window));

        Assert.Empty(notJson);
    }

    private async Task<DemoDayWindow> SeedAsync(DateTimeOffset now)
    {
        DemoDayWindow window = DemoDay.WindowFor(now);

        await using SqlConnection connection = new(database.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        DemoDaySeeder seeder = new(connection, window);
        await seeder.SeedAsync(TestContext.Current.CancellationToken);

        return window;
    }

    private Task<List<string>> DayOrdersAsync(DemoDayWindow window)
    {
        return database.ReadTextAsync(DayOrders, Time(window.ClosesAt), OrderIdsOf(window));
    }

    private static string OrderIdsOf(DemoDayWindow window)
    {
        return $"{window.Day:yyMMdd}-DEMO%";
    }

    private static string Time(DateTimeOffset time)
    {
        return time.ToString("O");
    }

    private static int Count(List<string> orders, string prefix)
    {
        return orders.Count(order => order.StartsWith(prefix, StringComparison.Ordinal));
    }
}
