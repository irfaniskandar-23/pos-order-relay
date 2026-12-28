using System.Globalization;
using GrabOrders;
using Microsoft.Data.SqlClient;

namespace DemoData;

/// <summary>
/// Writes the demo day, or runs one of the daily orders' database steps: exit 0 when it went well, 1 when not, 2 for a typo.
/// </summary>
public static class Commands
{
    private const string ConnectionSetting = "ConnectionStrings__relay";

    private const string ConnectionOption = "--connection";

    private const string FirstDayOption = "--first-day";

    private const string DayFormat = "yyyy-MM-dd";

    private const string DemoDayCommand = "demo-day";

    private const string CheckStorageCommand = "check-storage";

    private const string AddStoresCommand = "add-stores";

    private const string CheckOrdersCommand = "check-orders";

    private const string RecordOption = "--record";

    private const int ShownProblems = 20;

    private const string OptionPrefix = "--";

    private const int Done = 0;

    private const int Failed = 1;

    private const int Misused = 2;

    /// <summary>
    /// An order the POS always fails uses its 5 tries over about 15 minutes (M5 simulator design).
    /// </summary>
    private static readonly TimeSpan _longestWait = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan _checkEvery = TimeSpan.FromMinutes(5);

    private const string Usage = """
        Commands:
          demo-day                             write today's demo day; also what runs with no command
          check-storage                        fail when the database is close to its free 32 GB
          add-stores --first-day yyyy-MM-dd    set up the merchants that get daily orders today
          check-orders --record <file>         wait up to 30 minutes for every order sent to finish

        Each takes --connection, or reads ConnectionStrings__relay.
        """;

    public static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter errors)
    {
        string command = CommandOf(args);
        string? record = Option(args, RecordOption);
        string? firstDayText = Option(args, FirstDayOption);
        bool hasFirstDay = DateOnly.TryParseExact(firstDayText, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly firstDay);

        bool isKnown = command is DemoDayCommand or CheckStorageCommand or AddStoresCommand or CheckOrdersCommand;
        bool lacksFirstDay = command == AddStoresCommand && !hasFirstDay;
        bool lacksRecord = command == CheckOrdersCommand && !File.Exists(record);
        if (!isKnown || lacksFirstDay || lacksRecord)
        {
            errors.WriteLine(Usage);
            return Misused;
        }

        string? connectionString = Option(args, ConnectionOption);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            connectionString = Environment.GetEnvironmentVariable(ConnectionSetting);
        }

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            errors.WriteLine($"Give the relay database's connection string with {ConnectionOption}, or set {ConnectionSetting}.");
            return Failed;
        }

        if (command == CheckOrdersCommand)
        {
            return await CheckOrdersAsync(connectionString, record!, output, errors);
        }

        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync();

        switch (command)
        {
            case CheckStorageCommand:
                return await CheckStorageAsync(connection, output, errors);

            case AddStoresCommand:
                return await AddStoresAsync(connection, firstDay, output);

            default:
                return await WriteDemoDayAsync(connection, output);
        }
    }

    private static async Task<int> WriteDemoDayAsync(SqlConnection connection, TextWriter output)
    {
        DemoDayWindow window = DemoDay.WindowFor(DateTimeOffset.UtcNow);
        DemoDaySeeder seeder = new(connection, window);
        int written = await seeder.SeedAsync(CancellationToken.None);

        output.WriteLine($"Wrote {written} orders for {window.Day:yyyy-MM-dd} (Malaysia time) at the demo stores.");
        return Done;
    }

    private static async Task<int> CheckStorageAsync(SqlConnection connection, TextWriter output, TextWriter errors)
    {
        StorageUse storage = await StorageUse.ReadAsync(connection, CancellationToken.None);
        string use = storage.Describe();
        if (!storage.HasRoom)
        {
            errors.WriteLine($"{use} No daily orders are sent until there's room.");
            return Failed;
        }

        output.WriteLine(use);
        return Done;
    }

    private static async Task<int> AddStoresAsync(SqlConnection connection, DateOnly firstDay, TextWriter output)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        DateOnly today = MalaysianDay.Of(now);
        IReadOnlyList<DailyMerchant> merchants = DailyMerchants.ActiveOn(firstDay, today);
        var stores = merchants
            .SelectMany(merchant => merchant.Stores)
            .ToList();

        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await StoreSetup.AddMissingAsync(connection, transaction, stores, now, CancellationToken.None);
        await transaction.CommitAsync();

        output.WriteLine($"{merchants.Count} merchants with {stores.Count} stores are set up for {today:yyyy-MM-dd} (Malaysia time).");
        return Done;
    }

    /// <summary>
    /// A new connection for each look, so a dropped one can't fail a long wait.
    /// </summary>
    private static async Task<int> CheckOrdersAsync(string connectionString, string record, TextWriter output, TextWriter errors)
    {
        IReadOnlyList<SentDailyOrder> orders = await DailyRecord.ReadAsync(record, CancellationToken.None);
        DateTimeOffset giveUpAt = DateTimeOffset.UtcNow.Add(_longestWait);

        while (true)
        {
            IReadOnlyList<string> problems = await ProblemsAsync(connectionString, orders);
            if (problems.Count == 0)
            {
                output.WriteLine($"All {orders.Count} orders were received and ended as planned.");
                return Done;
            }

            output.WriteLine($"{orders.Count - problems.Count} of {orders.Count} orders have ended as planned.");
            if (DateTimeOffset.UtcNow >= giveUpAt)
            {
                errors.WriteLine($"{problems.Count} orders are missing, unfinished or ended another way:");
                foreach (string problem in problems.Take(ShownProblems))
                {
                    errors.WriteLine($"  {problem}");
                }

                return Failed;
            }

            await Task.Delay(_checkEvery);
        }
    }

    private static async Task<IReadOnlyList<string>> ProblemsAsync(string connectionString, IReadOnlyList<SentDailyOrder> orders)
    {
        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync();
        return await OrderCheck.FindProblemsAsync(connection, orders, CancellationToken.None);
    }

    private static string CommandOf(string[] args)
    {
        if (args.Length == 0 || args[0].StartsWith(OptionPrefix, StringComparison.Ordinal))
        {
            return DemoDayCommand;
        }

        return args[0];
    }

    private static string? Option(string[] args, string name)
    {
        int index = Array.IndexOf(args, name);
        if (index < 0 || index + 1 >= args.Length)
        {
            return null;
        }

        return args[index + 1];
    }
}
