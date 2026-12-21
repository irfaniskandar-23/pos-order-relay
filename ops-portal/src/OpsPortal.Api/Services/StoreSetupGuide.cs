using System.Reflection;

namespace OpsPortal.Api.Services;

public sealed class StoreSetupGuide
{
    private const string FileName = "store-setup-guide.md";
    private const string SourcePath = "docs/engineering/" + FileName;
    private const string SectionStart = "\n## ";

    private static readonly Dictionary<string, string> _headings = new(StringComparer.Ordinal)
    {
        ["merchant-and-pos-key"] = "Merchant and POS key",
        ["store-and-platform-mapping"] = "Store and platform mapping",
        ["verify-the-first-order"] = "Verify the first order",
        ["when-an-order-is-waiting-for-setup"] = "When an order is waiting for setup",
    };

    private readonly string[] _sections;

    private StoreSetupGuide(string[] sections)
    {
        _sections = sections;
    }

    public static IReadOnlyCollection<string> Topics
    {
        get
        {
            return _headings.Keys;
        }
    }

    public static StoreSetupGuide Load()
    {
        Assembly assembly = typeof(StoreSetupGuide).Assembly;
        using Stream? stream = assembly.GetManifestResourceStream(FileName);
        if (stream is null)
        {
            throw new InvalidOperationException($"{FileName} isn't built into the portal assembly.");
        }

        using StreamReader reader = new(stream);
        string markdown = reader.ReadToEnd();
        string[] sections = markdown.Split(SectionStart);
        return new StoreSetupGuide(sections);
    }

    public Section? Find(string topic)
    {
        if (!_headings.TryGetValue(topic, out string? heading))
        {
            return null;
        }

        foreach (string section in _sections)
        {
            int headingEnd = section.IndexOf('\n');
            if (headingEnd < 0)
            {
                continue;
            }

            string sectionHeading = section[..headingEnd].TrimEnd('\r');
            if (!string.Equals(sectionHeading, heading, StringComparison.Ordinal))
            {
                continue;
            }

            string text = section[(headingEnd + 1)..].Trim();
            if (text.Length == 0)
            {
                return null;
            }

            return new Section(heading, text, $"{SourcePath}#{topic}");
        }

        return null;
    }

    public sealed record Section(
        string Heading,
        string Text,
        string Source);
}
