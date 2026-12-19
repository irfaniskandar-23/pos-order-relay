using System.Globalization;
using System.Text.Json;
using GrabOrders;

namespace GrabSimulator;

/// <summary>
/// Where the simulator sends and the keys it uses: local by default, or what <c>demo.ps1</c> looks up for Azure (M5 simulator design).
/// </summary>
public sealed record SimulatorSettings(
    Uri OrderPlaneUrl,

    Uri MockPosUrl,

    string ClientId,

    string ClientSecret,

    int PosCustomerId,

    string PosKey,

    string SwitchKey,

    string AdminToken,

    string RecordFile,

    TimeSpan TallyWait,

    IReadOnlyList<string> Stores
)
{
    /// <summary>
    /// The AppHost's <c>appsettings.json</c>, copied next to the simulator by its project file.
    /// </summary>
    private const string LocalSettingsFile = "local-settings.json";

    private const string Prefix = "GrabSimulator__";

    private const string LocalOrderPlane = "http://localhost:7071";

    private const string LocalMockPos = "http://localhost:5096";

    private const string RecordFolder = "pos-order-relay-demo";

    private const string LocalRecordFile = "local-orders.jsonl";

    private static readonly TimeSpan _localTallyWait = TimeSpan.FromMinutes(3);

    /// <summary>
    /// The local values, each replaced by its <c>GrabSimulator__</c> variable when one is set.
    /// </summary>
    public static SimulatorSettings Load(IReadOnlyDictionary<string, string?> environment)
    {
        string path = Path.Combine(AppContext.BaseDirectory, LocalSettingsFile);
        string json = File.ReadAllText(path);
        using var document = JsonDocument.Parse(json);
        JsonElement local = document.RootElement;

        string orderPlane = Pick(environment, "OrderPlaneUrl", LocalOrderPlane);
        string mockPos = Pick(environment, "MockPosUrl", LocalMockPos);
        string clientId = Pick(environment, "ClientId", Read(local, "LocalOAuthClient", "ClientId"));
        string clientSecret = Pick(environment, "ClientSecret", Read(local, "LocalOAuthClient", "Secret"));
        string customer = Pick(environment, "PosCustomerId", Read(local, "LocalPosKey", "CustomerId"));
        string posKey = Pick(environment, "PosKey", Read(local, "LocalPosKey", "Key"));
        string switchKey = Pick(environment, "SwitchKey", Read(local, "LocalSwitchKey", "Key"));
        string adminToken = PickAdminToken(environment, local);
        string recordFile = Pick(environment, "RecordFile", DefaultRecordFile());
        string tallyWait = Pick(environment, "TallyWait", _localTallyWait.ToString());
        string stores = Pick(environment, "Stores", DefaultStores());

        return new SimulatorSettings(
            WithSlash(orderPlane),
            WithSlash(mockPos),
            clientId,
            clientSecret,
            int.Parse(customer, CultureInfo.InvariantCulture),
            posKey,
            switchKey,
            adminToken,
            recordFile,
            TimeSpan.Parse(tallyWait, CultureInfo.InvariantCulture),
            stores.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private static string Pick(IReadOnlyDictionary<string, string?> environment, string name, string localValue)
    {
        bool found = environment.TryGetValue(Prefix + name, out string? value);
        if (!found || string.IsNullOrWhiteSpace(value))
        {
            return localValue;
        }

        return value;
    }

    /// <summary>
    /// Azure's token comes from <c>az</c>; locally the simulator signs one, as the portal does in Development.
    /// </summary>
    private static string PickAdminToken(IReadOnlyDictionary<string, string?> environment, JsonElement local)
    {
        string fromEnvironment = Pick(environment, "AdminToken", "");
        if (fromEnvironment.Length > 0)
        {
            return fromEnvironment;
        }

        string key = Read(local, "LocalAdminKey", "Key");
        string audience = Read(local, "LocalAdminKey", "Audience");
        return LocalAdminToken.Create(key, audience);
    }

    private static string Read(JsonElement local, string section, string name)
    {
        JsonElement value = local.GetProperty(section).GetProperty(name);
        if (value.ValueKind == JsonValueKind.Number)
        {
            return value.GetRawText();
        }

        return value.GetString()!;
    }

    private static string DefaultRecordFile()
    {
        string folder = Path.Combine(Path.GetTempPath(), RecordFolder);
        return Path.Combine(folder, LocalRecordFile);
    }

    /// <summary>
    /// Kopi Kita's two stores: customer 1042 has a POS key locally and live (M5 demo day design).
    /// </summary>
    private static string DefaultStores()
    {
        string[] stores = [DemoStores.KopiKitaBangsar.PlatformStoreId, DemoStores.KopiKitaMidValley.PlatformStoreId];
        return string.Join(',', stores);
    }

    /// <summary>
    /// Relative paths only add to a base address that ends in a slash.
    /// </summary>
    private static Uri WithSlash(string url)
    {
        string trimmed = url.TrimEnd('/');
        return new Uri(trimmed + "/");
    }
}
