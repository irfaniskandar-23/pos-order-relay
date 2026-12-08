using System.Text.Json;
using OrderPlane.Functions.Core.Processing;

namespace OrderPlane.Functions.Adapters.Platforms.Grab;

/// <summary>
/// Maps a Grab order exactly, or says why it can't; never a guess (M1.10 design).
/// </summary>
internal static class GrabOrderMapping
{
    private const string Ringgit = "MYR";

    /// <summary>
    /// Sen: the POS's prices have two decimals.
    /// </summary>
    private const int SenExponent = 2;

    public static OrderMapping Map(string rawPayload)
    {
        GrabOrderDto? order;
        try
        {
            order = JsonSerializer.Deserialize<GrabOrderDto>(rawPayload);
        }
        catch (JsonException exception)
        {
            return OrderMapping.Refused(UnreadableReason(exception));
        }

        if (order is null)
        {
            return OrderMapping.Refused("The payload is empty.");
        }

        return MapOrder(order);
    }

    private static OrderMapping MapOrder(GrabOrderDto order)
    {
        if (string.IsNullOrWhiteSpace(order.OrderId))
        {
            return OrderMapping.Refused("The order has no orderID.");
        }

        if (order.Currency?.Code != Ringgit || order.Currency.Exponent != SenExponent)
        {
            return OrderMapping.Refused($"The order isn't in {Ringgit} with {SenExponent} decimals.");
        }

        if (order.Items is null || order.Items.Count == 0)
        {
            return OrderMapping.Refused("The order has no items.");
        }

        List<StandardOrderLine> lines = [];
        for (int position = 0; position < order.Items.Count; position++)
        {
            GrabItemDto? item = order.Items[position];
            string? problem = ProblemWith(item, position);
            if (problem is not null)
            {
                return OrderMapping.Refused(problem);
            }

            StandardOrderLine line = ToLine(item!);
            lines.Add(line);
        }

        StandardOrder standardOrder = new(order.OrderId, lines);
        return OrderMapping.Mapped(standardOrder);
    }

    /// <summary>
    /// Names the field that has the wrong type, such as <c>$.items[0].quantity</c>, so support staff can act.
    /// </summary>
    private static string UnreadableReason(JsonException exception)
    {
        if (exception.Path is null)
        {
            return "The payload isn't valid JSON.";
        }

        return $"The field {exception.Path} has the wrong type.";
    }

    /// <summary>
    /// Why an item can't be mapped, naming it by its code where it has one.
    /// </summary>
    private static string? ProblemWith(GrabItemDto? item, int position)
    {
        int itemNumber = position + 1;
        if (item is null || string.IsNullOrWhiteSpace(item.Id))
        {
            return $"Item {itemNumber} has no item code.";
        }

        if (item.Quantity is null || item.Quantity < 1)
        {
            return $"Item {item.Id} has a quantity under 1.";
        }

        if (item.Price is null || item.Price < 0)
        {
            return $"Item {item.Id} has no price, or a negative one.";
        }

        if (item.Modifiers is not null && item.Modifiers.Count > 0)
        {
            return $"Item {item.Id} has add-ons. Add-ons aren't supported yet.";
        }

        return null;
    }

    private static StandardOrderLine ToLine(GrabItemDto item)
    {
        string? note = null;
        if (!string.IsNullOrWhiteSpace(item.Specifications))
        {
            note = item.Specifications;
        }

        return new StandardOrderLine(item.Id!, item.Quantity!.Value, item.Price!.Value, note);
    }
}
