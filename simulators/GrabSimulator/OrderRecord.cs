using System.Text.Json;

namespace GrabSimulator;

/// <summary>
/// Every webhook the simulator sent, one JSON line each, so <c>tally</c> can check them later (M5 simulator design).
/// </summary>
public sealed class OrderRecord(string path)
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public string Path
    {
        get
        {
            return path;
        }
    }

    public async Task AddAsync(SentOrder order, CancellationToken cancellationToken)
    {
        string? folder = System.IO.Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        string line = JsonSerializer.Serialize(order, _json);
        await File.AppendAllTextAsync(path, line + Environment.NewLine, cancellationToken);
    }

    /// <summary>
    /// The mock POS forgets its orders when the stack restarts, so an old record would show them lost.
    /// </summary>
    public void Clear()
    {
        File.Delete(path);
    }

    public async Task<IReadOnlyList<SentOrder>> ReadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        string[] lines = await File.ReadAllLinesAsync(path, cancellationToken);
        return lines
            .Where(IsNotBlank)
            .Select(Parse)
            .ToList();
    }

    private static bool IsNotBlank(string line)
    {
        return !string.IsNullOrWhiteSpace(line);
    }

    private static SentOrder Parse(string line)
    {
        return JsonSerializer.Deserialize<SentOrder>(line, _json)!;
    }
}
