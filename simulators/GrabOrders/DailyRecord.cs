using System.Text.Json;

namespace GrabOrders;

/// <summary>
/// The file that carries a day's orders from the sending to the check (daily orders design).
/// </summary>
public static class DailyRecord
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public static async Task WriteAsync(string path, IReadOnlyList<SentDailyOrder> orders, CancellationToken cancellationToken)
    {
        string json = JsonSerializer.Serialize(orders, _json);
        await File.WriteAllTextAsync(path, json, cancellationToken);
    }

    public static async Task<IReadOnlyList<SentDailyOrder>> ReadAsync(string path, CancellationToken cancellationToken)
    {
        string json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<List<SentDailyOrder>>(json, _json)!;
    }
}
