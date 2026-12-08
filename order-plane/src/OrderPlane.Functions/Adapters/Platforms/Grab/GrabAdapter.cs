using System.Text;
using System.Text.Json;
using OrderPlane.Functions.Core.Ingest;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.Functions.Core.Processing;

namespace OrderPlane.Functions.Adapters.Platforms.Grab;

/// <summary>
/// GrabFood's Submit Order payload (ADR-0007).
/// <see href="https://developer.grab.com/docs/grabfood/api/v1-1-3"/>
/// </summary>
public sealed class GrabAdapter : IPlatformAdapter
{
    public const string Code = "grab";

    private const string OrderIdField = "orderID";
    private const string StoreIdField = "merchantID";
    private const string ShortOrderNumberField = "shortOrderNumber";
    private const string FeatureFlagsField = "featureFlags";
    private const string EditFlagField = "isMexEditOrder";

    /// <summary>
    /// The columns' sizes (data model: Orders).
    /// </summary>
    private const int IdMaxLength = 64;
    private const int ShortOrderNumberMaxLength = 32;

    public string Platform => Code;

    public EnvelopeReading ReadEnvelope(string rawBody)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(rawBody);
        }
        catch (JsonException)
        {
            return EnvelopeReading.Unreadable("The body isn't JSON.");
        }

        using (document)
        {
            return ReadOrder(document.RootElement);
        }
    }

    public OrderMapping ToStandardOrder(string rawPayload)
    {
        return GrabOrderMapping.Map(rawPayload);
    }

    private static EnvelopeReading ReadOrder(JsonElement order)
    {
        if (order.ValueKind != JsonValueKind.Object)
        {
            return EnvelopeReading.Unreadable("The body isn't a JSON object.");
        }

        string? orderId = ReadText(order, OrderIdField, IdMaxLength);
        if (orderId is null)
        {
            return EnvelopeReading.Unreadable($"{OrderIdField} is missing, empty, too long or not ASCII.");
        }

        string? storeId = ReadText(order, StoreIdField, IdMaxLength);
        if (storeId is null)
        {
            return EnvelopeReading.Unreadable($"{StoreIdField} is missing, empty, too long or not ASCII.");
        }

        string? shortOrderNumber = ReadText(order, ShortOrderNumberField, ShortOrderNumberMaxLength);
        bool isEdit = IsEdit(order);

        InboundEnvelope envelope = new(orderId, storeId, shortOrderNumber, isEdit);
        return EnvelopeReading.Read(envelope);
    }

    /// <summary>
    /// Text that fits its <c>varchar</c> column, or <c>null</c>.
    /// </summary>
    private static string? ReadText(JsonElement order, string field, int maxLength)
    {
        if (!order.TryGetProperty(field, out JsonElement value))
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        string text = value.GetString()!;
        if (text.Length == 0 || text.Length > maxLength || !Ascii.IsValid(text))
        {
            return null;
        }

        return text;
    }

    private static bool IsEdit(JsonElement order)
    {
        if (!order.TryGetProperty(FeatureFlagsField, out JsonElement flags))
        {
            return false;
        }

        if (flags.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (!flags.TryGetProperty(EditFlagField, out JsonElement editFlag))
        {
            return false;
        }

        return editFlag.ValueKind == JsonValueKind.True;
    }
}
