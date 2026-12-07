using GrabOrders;
using OrderPlane.Functions.Adapters.Platforms.Grab;
using OrderPlane.Functions.Core.Ingest;
using Xunit;

namespace OrderPlane.UnitTests.Platforms;

/// <summary>
/// The webhook reads only the envelope; everything else stays raw (ADR-0003 §2, ADR-0007).
/// </summary>
public sealed class GrabAdapterTests
{
    private const string OrderId = "123-CYNKLPCVRN5";

    private readonly GrabAdapter _adapter = new();

    [Fact]
    public void A_new_order_gives_its_four_fields()
    {
        EnvelopeReading reading = _adapter.ReadEnvelope(GrabOrderSamples.NewOrder(OrderId));

        InboundEnvelope expected = new(OrderId, GrabOrderSamples.StoreId, GrabOrderSamples.ShortOrderNumber, IsEdit: false);
        Assert.Equal(expected, reading.Envelope);
        Assert.Null(reading.Problem);
    }

    [Fact]
    public void An_edit_says_so()
    {
        EnvelopeReading reading = _adapter.ReadEnvelope(GrabOrderSamples.Edit(OrderId, teaQuantity: 2));

        Assert.True(reading.Envelope?.IsEdit);
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    [InlineData("""{"merchantID":"1-CYNGRUNGSBCCC"}""")]
    [InlineData("""{"orderID":"123-CYNKLPCVRN5"}""")]
    [InlineData("""{"orderID":123,"merchantID":"1-CYNGRUNGSBCCC"}""")]
    [InlineData("""{"orderID":"","merchantID":"1-CYNGRUNGSBCCC"}""")]
    [InlineData("""{"orderID":"123-CYNKLPCVRN5","merchantID":null}""")]
    [InlineData("""{"orderID":"订单-1","merchantID":"1-CYNGRUNGSBCCC"}""")]
    public void A_body_without_a_storable_order_and_store_is_unreadable(string body)
    {
        EnvelopeReading reading = _adapter.ReadEnvelope(body);

        Assert.Null(reading.Envelope);
        Assert.NotNull(reading.Problem);
    }

    [Fact]
    public void An_id_longer_than_its_column_is_unreadable()
    {
        string longId = new('A', 65);
        string body = $$"""{"orderID":"{{longId}}","merchantID":"1-CYNGRUNGSBCCC"}""";

        EnvelopeReading reading = _adapter.ReadEnvelope(body);

        Assert.Null(reading.Envelope);
    }

    [Fact]
    public void An_id_that_fills_its_column_is_read()
    {
        string fullId = new('A', 64);
        string body = $$"""{"orderID":"{{fullId}}","merchantID":"1-CYNGRUNGSBCCC"}""";

        EnvelopeReading reading = _adapter.ReadEnvelope(body);

        Assert.Equal(fullId, reading.Envelope?.PlatformOrderId);
    }

    [Theory]
    [InlineData("""{"orderID":"1","merchantID":"2"}""")]
    [InlineData("""{"orderID":"1","merchantID":"2","shortOrderNumber":42}""")]
    [InlineData("""{"orderID":"1","merchantID":"2","shortOrderNumber":"GF-123456789012345678901234567890"}""")]
    public void A_missing_or_unstorable_short_number_is_left_empty(string body)
    {
        EnvelopeReading reading = _adapter.ReadEnvelope(body);

        Assert.NotNull(reading.Envelope);
        Assert.Null(reading.Envelope.PlatformShortOrderNumber);
    }

    [Theory]
    [InlineData("""{"orderID":"1","merchantID":"2"}""")]
    [InlineData("""{"orderID":"1","merchantID":"2","featureFlags":null}""")]
    [InlineData("""{"orderID":"1","merchantID":"2","featureFlags":{"isMexEditOrder":"true"}}""")]
    public void Without_a_true_edit_flag_it_isnt_an_edit(string body)
    {
        EnvelopeReading reading = _adapter.ReadEnvelope(body);

        Assert.False(reading.Envelope?.IsEdit);
    }
}
