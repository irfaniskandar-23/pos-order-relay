namespace MockPos;

/// <summary>
/// The demo's failure modes, kept in memory: a restart turns them all off (DEMO-2, M2 design).
/// </summary>
public sealed class FailureSwitches
{
    public const string PosOutage = "pos-outage";

    public const string ExpiredKey = "expired-key";

    private static readonly string[] _names = [PosOutage, ExpiredKey];

    private readonly Lock _lock = new();

    /// <summary>
    /// Per switch, the customers it's on for; an empty customer means everyone.
    /// </summary>
    private readonly Dictionary<string, HashSet<int?>> _on = [];

    public static bool Exists(string name)
    {
        return _names.Contains(name);
    }

    /// <summary>
    /// Off without a customer turns the switch off for everyone.
    /// </summary>
    public void Set(string name, bool on, int? posCustomerId)
    {
        lock (_lock)
        {
            if (!_on.TryGetValue(name, out HashSet<int?>? customers))
            {
                customers = [];
                _on[name] = customers;
            }

            if (on)
            {
                customers.Add(posCustomerId);
            }
            else if (posCustomerId is null)
            {
                customers.Clear();
            }
            else
            {
                customers.Remove(posCustomerId);
            }
        }
    }

    public bool IsOn(string name, int posCustomerId)
    {
        lock (_lock)
        {
            if (!_on.TryGetValue(name, out HashSet<int?>? customers))
            {
                return false;
            }

            return customers.Contains(null) || customers.Contains(posCustomerId);
        }
    }

    public List<SwitchDto> List()
    {
        List<SwitchDto> on = [];
        lock (_lock)
        {
            foreach (KeyValuePair<string, HashSet<int?>> entry in _on)
            {
                foreach (int? posCustomerId in entry.Value)
                {
                    on.Add(new SwitchDto(entry.Key, posCustomerId));
                }
            }
        }

        return on;
    }
}

/// <summary>
/// A switch that's on, for one customer or, with none, for everyone.
/// </summary>
public sealed record SwitchDto(
    string Name,

    int? PosCustomerId
);

public sealed record SwitchRequestDto(
    bool On,

    int? PosCustomerId
);
