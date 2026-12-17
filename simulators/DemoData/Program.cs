using DemoData;
using Microsoft.Data.SqlClient;

const string ConnectionSetting = "ConnectionStrings__relay";
const string ConnectionOption = "--connection";

string? connectionString = Environment.GetEnvironmentVariable(ConnectionSetting);
int optionIndex = Array.IndexOf(args, ConnectionOption);

if (optionIndex >= 0 && optionIndex + 1 < args.Length)
{
    connectionString = args[optionIndex + 1];
}

if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine($"Give the relay database's connection string with {ConnectionOption}, or set {ConnectionSetting}.");
    return 1;
}

DemoDayWindow window = DemoDay.WindowFor(DateTimeOffset.UtcNow);

await using SqlConnection connection = new(connectionString);
await connection.OpenAsync();

DemoDaySeeder seeder = new(connection, window);
int written = await seeder.SeedAsync(CancellationToken.None);

Console.WriteLine($"Wrote {written} orders for {window.Day:yyyy-MM-dd} (Malaysia time) at the demo stores.");
return 0;
