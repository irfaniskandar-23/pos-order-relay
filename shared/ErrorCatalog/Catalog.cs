using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ErrorCatalog;

/// <summary>
/// Each reason code's words for support staff (PRD CAT-1, ADR-0024 §3).
/// </summary>
public sealed class Catalog
{
    private const string FileName = "catalog.json";

    /// <summary>
    /// What an unknown code shows, because it marks a gap in the catalog (PRD CAT-2).
    /// </summary>
    public static readonly CatalogEntry Unclassified = new(
        "Unclassified",
        "This reason isn't in the catalog yet.",
        [],
        WhoFixes.Engineering,
        Rerun.Escalate,
        "Escalate to engineering, so the reason gets a catalog entry.",
        []);

    /// <summary>
    /// Strict, so a missing field or a misspelt value fails on load, never on a page.
    /// </summary>
    private static readonly JsonSerializerOptions _options = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private readonly Dictionary<string, CatalogEntry> _entries;

    private Catalog(Dictionary<string, CatalogEntry> entries)
    {
        _entries = entries;
    }

    public IReadOnlyCollection<string> Codes
    {
        get
        {
            return _entries.Keys;
        }
    }

    public static Catalog Load()
    {
        Assembly assembly = typeof(Catalog).Assembly;
        using Stream? stream = assembly.GetManifestResourceStream(FileName);
        if (stream is null)
        {
            throw new InvalidOperationException($"{FileName} isn't built into the catalog's assembly.");
        }

        Dictionary<string, CatalogEntry>? entries = JsonSerializer.Deserialize<Dictionary<string, CatalogEntry>>(stream, _options);
        if (entries is null)
        {
            throw new InvalidOperationException($"{FileName} is empty.");
        }

        return new Catalog(entries);
    }

    public CatalogEntry Find(string code)
    {
        if (_entries.TryGetValue(code, out CatalogEntry? entry))
        {
            return entry;
        }

        return Unclassified;
    }
}
