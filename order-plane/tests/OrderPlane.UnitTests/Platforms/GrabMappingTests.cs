using System.Text.Json.Nodes;
using GrabOrders;
using OrderPlane.Functions.Adapters.Platforms.Grab;
using OrderPlane.Functions.Core.Processing;
using Xunit;

namespace OrderPlane.UnitTests.Platforms;

/// <summary>
/// A Grab order maps to a standard order exactly, or is refused with a reason (M1.10 design).
/// </summary>
public sealed class GrabMappingTests
{
    private const string OrderId = "123-CYNKLPCVRN5";

    private readonly GrabAdapter _adapter = new();

    [Fact]
    public void The_sample_order_maps_to_one_line_with_its_note()
    {
        OrderMapping mapping = _adapter.ToStandardOrder(GrabOrderSamples.NewOrder(OrderId));

        StandardOrderLine expected = new(GrabOrderSamples.TeaCode, 1, 450, "少糖, less sugar");
        Assert.Null(mapping.Problem);
        Assert.Equal(OrderId, mapping.Order!.ExternalOrderId);
        Assert.Equal([expected], mapping.Order.Lines);
    }

    [Fact]
    public void An_edit_maps_its_new_quantity()
    {
        OrderMapping mapping = _adapter.ToStandardOrder(GrabOrderSamples.Edit(OrderId, teaQuantity: 3));

        Assert.Equal(3, mapping.Order!.Lines[0].Quantity);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("an array")]
    [InlineData("no order id")]
    [InlineData("another currency")]
    [InlineData("no decimals")]
    [InlineData("no items")]
    [InlineData("items not a list")]
    [InlineData("an item without an id")]
    [InlineData("a quantity of 0")]
    [InlineData("a quantity as text")]
    [InlineData("a negative price")]
    public void An_order_it_cant_map_exactly_is_refused(string problem)
    {
        OrderMapping mapping = _adapter.ToStandardOrder(PayloadWith(problem));

        Assert.Null(mapping.Order);
        Assert.False(string.IsNullOrWhiteSpace(mapping.Problem));
    }

    /// <summary>
    /// Support staff read the reason on the ops page, so it says which field is wrong.
    /// </summary>
    [Fact]
    public void A_field_of_the_wrong_type_is_named_in_the_reason()
    {
        OrderMapping mapping = _adapter.ToStandardOrder(PayloadWith("a quantity as text"));

        Assert.Contains("items[0].quantity", mapping.Problem);
    }

    [Fact]
    public void An_item_with_add_ons_is_refused_by_its_code()
    {
        JsonObject order = SampleOrder();
        JsonObject modifier = new() { ["id"] = "AD001", ["price"] = 150, ["quantity"] = 1 };
        FirstItem(order)["modifiers"] = new JsonArray(modifier);

        OrderMapping mapping = _adapter.ToStandardOrder(order.ToJsonString());

        Assert.Null(mapping.Order);
        Assert.Contains(GrabOrderSamples.TeaCode, mapping.Problem);
        Assert.Contains("Add-ons", mapping.Problem);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Missing_or_null_modifiers_are_no_add_ons(bool removed)
    {
        JsonObject order = SampleOrder();
        if (removed)
        {
            FirstItem(order).Remove("modifiers");
        }
        else
        {
            FirstItem(order)["modifiers"] = null;
        }

        OrderMapping mapping = _adapter.ToStandardOrder(order.ToJsonString());

        Assert.NotNull(mapping.Order);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void A_blank_note_is_no_note(string? note)
    {
        JsonObject order = SampleOrder();
        if (note is null)
        {
            FirstItem(order).Remove("specifications");
        }
        else
        {
            FirstItem(order)["specifications"] = note;
        }

        OrderMapping mapping = _adapter.ToStandardOrder(order.ToJsonString());

        Assert.Null(mapping.Order!.Lines[0].Note);
    }

    [Fact]
    public void A_free_item_is_mapped()
    {
        JsonObject order = SampleOrder();
        FirstItem(order)["price"] = 0;

        OrderMapping mapping = _adapter.ToStandardOrder(order.ToJsonString());

        Assert.Equal(0, mapping.Order!.Lines[0].UnitPrice);
    }

    [Fact]
    public void The_same_code_twice_stays_two_lines()
    {
        JsonObject order = SampleOrder();
        JsonNode second = FirstItem(order).DeepClone();
        second["quantity"] = 2;
        order["items"]!.AsArray().Add(second);

        OrderMapping mapping = _adapter.ToStandardOrder(order.ToJsonString());

        int[] quantities = mapping.Order!.Lines.Select(line => line.Quantity).ToArray();
        Assert.Equal([1, 2], quantities);
    }

    private static JsonObject SampleOrder()
    {
        string payload = GrabOrderSamples.NewOrder(OrderId);
        return JsonNode.Parse(payload)!.AsObject();
    }

    private static JsonObject FirstItem(JsonObject order)
    {
        return order["items"]![0]!.AsObject();
    }

    /// <summary>
    /// The sample order with one thing wrong, named as the theory names it.
    /// </summary>
    private static string PayloadWith(string problem)
    {
        if (problem == "not json")
        {
            return "{not json";
        }

        if (problem == "an array")
        {
            return "[]";
        }

        JsonObject order = SampleOrder();
        switch (problem)
        {
            case "no order id":
                order.Remove("orderID");
                break;
            case "another currency":
                order["currency"]!["code"] = "SGD";
                break;
            case "no decimals":
                order["currency"]!["exponent"] = 0;
                break;
            case "no items":
                order["items"] = new JsonArray();
                break;
            case "items not a list":
                order["items"] = new JsonObject();
                break;
            case "an item without an id":
                FirstItem(order).Remove("id");
                break;
            case "a quantity of 0":
                FirstItem(order)["quantity"] = 0;
                break;
            case "a quantity as text":
                FirstItem(order)["quantity"] = "2";
                break;
            case "a negative price":
                FirstItem(order)["price"] = -1;
                break;
        }

        return order.ToJsonString();
    }
}
