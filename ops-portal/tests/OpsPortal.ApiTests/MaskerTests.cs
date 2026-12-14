using System.Text.Json.Nodes;
using GrabOrders;
using OpsPortal.Api.Services;
using Xunit;

namespace OpsPortal.ApiTests;

/// <summary>Only a platform's safe fields come out as they are; everything else is masked (ADR-0014 §5).</summary>
public sealed class MaskerTests
{
    private const string OrderId = "123-CYNKLPCVRN5";

    private readonly Masker _masker = new();

    [Fact]
    public void A_grab_order_keeps_its_ids_items_and_prices()
    {
        string payload = GrabOrderSamples.NewOrder(OrderId);

        JsonNode masked = _masker.MaskPayload("grab", payload);

        Assert.Equal(OrderId, (string?)masked["orderID"]);
        Assert.Equal(GrabOrderSamples.ShortOrderNumber, (string?)masked["shortOrderNumber"]);
        Assert.Equal(GrabOrderSamples.TeaCode, (string?)masked["items"]![0]!["id"]);
        Assert.Equal(1, (int?)masked["items"]![0]!["quantity"]);
        Assert.Equal(950, (int?)masked["price"]!["total"]);
        Assert.Equal("MYR", (string?)masked["currency"]!["code"]);
    }

    [Fact]
    public void A_grab_order_hides_the_customer_and_the_note()
    {
        string payload = GrabOrderSamples.NewOrder(OrderId);

        JsonNode masked = _masker.MaskPayload("grab", payload);

        Assert.Equal("[masked: 6 chars]", (string?)masked["receiver"]!["name"]);
        Assert.Equal("[masked: 11 chars]", (string?)masked["receiver"]!["phones"]);
        Assert.Equal("[masked: 5 chars]", (string?)masked["receiver"]!["address"]!["postcode"]);
        Assert.Equal("[masked: 14 chars]", (string?)masked["items"]![0]!["specifications"]);
        Assert.Equal("[masked: 0 chars]", (string?)masked["membershipID"]);
    }

    [Fact]
    public void A_field_not_on_the_list_is_masked()
    {
        string payload = """{ "orderID": "A1", "loyaltyCard": "8800-1234", "receiver": { "email": "aisyah@example.com" } }""";

        JsonNode masked = _masker.MaskPayload("grab", payload);

        Assert.Equal("A1", (string?)masked["orderID"]);
        Assert.Equal("[masked: 9 chars]", (string?)masked["loyaltyCard"]);
        Assert.Equal("[masked: 18 chars]", (string?)masked["receiver"]!["email"]);
    }

    [Fact]
    public void Numbers_and_flags_off_the_list_are_masked_by_their_length()
    {
        string payload = """{ "tip": 12345, "vip": true }""";

        JsonNode masked = _masker.MaskPayload("grab", payload);

        Assert.Equal("[masked: 5 chars]", (string?)masked["tip"]);
        Assert.Equal("[masked: 4 chars]", (string?)masked["vip"]);
    }

    [Fact]
    public void The_shape_is_kept_and_nulls_stay_null()
    {
        string payload = """{ "campaigns": [ { "name": "Year end" }, { "name": "CNY" } ], "dineIn": null }""";

        JsonNode masked = _masker.MaskPayload("grab", payload);

        JsonArray campaigns = masked["campaigns"]!.AsArray();
        Assert.Equal(2, campaigns.Count);
        Assert.Equal("[masked: 3 chars]", (string?)campaigns[1]!["name"]);
        Assert.True(masked.AsObject().ContainsKey("dineIn"));
        Assert.Null(masked["dineIn"]);
    }

    [Theory]
    [InlineData("foodpanda")]
    [InlineData("Grab")]
    public void A_platform_without_a_list_has_everything_masked(string platform)
    {
        string payload = """{ "orderID": "A1" }""";

        JsonNode masked = _masker.MaskPayload(platform, payload);

        Assert.Equal("[masked: 2 chars]", (string?)masked["orderID"]);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("""{ "orderID": "A1", "orderID": "A2" }""")]
    [InlineData("null")]
    public void A_payload_that_is_not_one_json_object_is_masked_whole(string payload)
    {
        JsonNode masked = _masker.MaskPayload("grab", payload);

        Assert.Equal($"[masked: {payload.Length} chars]", (string?)masked);
    }

    [Fact]
    public void Text_is_masked_whole_with_its_length()
    {
        string masked = _masker.MaskText("Customer Aisyah not found");

        Assert.Equal("[masked: 25 chars]", masked);
    }
}
