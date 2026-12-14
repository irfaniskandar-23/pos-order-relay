using System.Text.Json;
using System.Text.Json.Nodes;
using Platforms;
using SafeFields;

namespace OpsPortal.Api.Services;

/// <summary>
/// Hides personal data on the server, keeping each value's length and the payload's shape (ADR-0014 §5).
/// </summary>
public sealed class Masker
{
    private const string ArrayItem = "[]";

    public string MaskText(string text)
    {
        return $"[masked: {text.Length} chars]";
    }

    /// <summary>Keeps only the platform's safe fields. Anything it can't read as one JSON object is masked whole.</summary>
    public JsonNode MaskPayload(string platformCode, string rawPayload)
    {
        JsonObject? payload = ParseObject(rawPayload);
        if (payload is null)
        {
            string maskedText = MaskText(rawPayload);
            return JsonValue.Create(maskedText);
        }

        IReadOnlySet<string> safeFields = SafeFieldsOf(platformCode);
        return MaskObject(payload, "", safeFields);
    }

    private static IReadOnlySet<string> SafeFieldsOf(string platformCode)
    {
        if (!PlatformCodes.TryParse(platformCode, out Platform platform))
        {
            return new HashSet<string>();
        }

        return SafeFieldLists.For(platform);
    }

    /// <summary>A repeated key would let one value hide another, so it counts as unreadable.</summary>
    private static JsonObject? ParseObject(string rawPayload)
    {
        var documentOptions = new JsonDocumentOptions { AllowDuplicateProperties = false };
        try
        {
            var node = JsonNode.Parse(rawPayload, null, documentOptions);
            if (node is JsonObject payload)
            {
                return payload;
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private JsonNode? MaskNode(JsonNode? node, string path, IReadOnlySet<string> safeFields)
    {
        if (node is null)
        {
            return null;
        }

        if (node is JsonObject item)
        {
            return MaskObject(item, path, safeFields);
        }

        if (node is JsonArray items)
        {
            return MaskArray(items, path, safeFields);
        }

        if (safeFields.Contains(path))
        {
            return node.DeepClone();
        }

        string text = TextOf(node);
        string maskedText = MaskText(text);
        return JsonValue.Create(maskedText);
    }

    private JsonObject MaskObject(JsonObject item, string path, IReadOnlySet<string> safeFields)
    {
        var masked = new JsonObject();
        foreach (KeyValuePair<string, JsonNode?> property in item)
        {
            string childPath = property.Key;
            if (path.Length > 0)
            {
                childPath = $"{path}.{property.Key}";
            }

            masked[property.Key] = MaskNode(property.Value, childPath, safeFields);
        }

        return masked;
    }

    private JsonArray MaskArray(JsonArray items, string path, IReadOnlySet<string> safeFields)
    {
        string elementPath = path + ArrayItem;
        var masked = new JsonArray();
        foreach (JsonNode? element in items)
        {
            JsonNode? maskedElement = MaskNode(element, elementPath, safeFields);
            masked.Add(maskedElement);
        }

        return masked;
    }

    /// <summary>A string's own characters; a number or flag as it's written in the payload.</summary>
    private static string TextOf(JsonNode value)
    {
        if (value.GetValueKind() == JsonValueKind.String)
        {
            return value.GetValue<string>();
        }

        return value.ToJsonString();
    }
}
