using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace Platforms;

/// <summary>A platform's code, as in URLs and <c>Orders.Platform</c>, and its name for people (ADR-0007).</summary>
public static class PlatformCodes
{
    /// <summary>Matches the code exactly, because platform codes are case-sensitive (ADR-0007).</summary>
    public static bool TryParse(string code, out Platform platform)
    {
        foreach (Platform candidate in Enum.GetValues<Platform>())
        {
            if (CodeOf(candidate) == code)
            {
                platform = candidate;
                return true;
            }
        }

        platform = default;
        return false;
    }

    public static string CodeOf(Platform platform)
    {
        string name = platform.ToString();
        return name.ToLowerInvariant();
    }

    public static string DisplayNameOf(Platform platform)
    {
        string name = platform.ToString();
        FieldInfo field = typeof(Platform).GetField(name)!;
        DisplayAttribute? display = field.GetCustomAttribute<DisplayAttribute>();
        if (display?.Name is null)
        {
            return name;
        }

        return display.Name;
    }
}
