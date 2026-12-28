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

    private const string OptionPrefix = "--";

    private const int Done = 0;

    private const int Failed = 1;

    private const int Misused = 2;

    private const string Usage = """
        Commands:
          demo-day                             write today's demo day; also what runs with no command
          check-storage                        fail when the database is close to its free 32 GB
          add-stores --first-day yyyy-MM-dd    set up the merchants that get daily orders today

        Each takes --connection, or reads ConnectionStrings__relay.
        """;

    public static async Task<int> RunAsync(string[] args, TextWriter output, TextWriter errors)
    {
        string command = CommandOf(args);
        string? firstDayText = Option(args, FirstDayOption);
        bool hasFirstDay = DateOnly.TryParseExact(firstDayText, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly firstDay);

        bool isKnown = command is DemoDayCommand or CheckStorageCommand or AddStoresCommand;
        if (!isKnown || (command == AddStoresCommand && !hasFirstDay))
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
        DateOnly today = DemoDay.MalaysianDay(now);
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
