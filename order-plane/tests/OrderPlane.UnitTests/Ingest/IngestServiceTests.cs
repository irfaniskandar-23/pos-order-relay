using System.Diagnostics;
using GrabOrders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using OrderPlane.Functions.Core.Ingest;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.UnitTests.Processing;
using Xunit;

namespace OrderPlane.UnitTests.Ingest;

/// <summary>
/// One test per row of ADR-0003 §3's table, plus the two refusals.
/// </summary>
public sealed class IngestServiceTests
{
    private const string Grab = "grab";
    private const string OrderId = "123-CYNKLPCVRN5";

    private readonly FakeOrderRepository _orders = new();
    private readonly FakeOutboxRepository _outbox = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeOutboxSender _sender = new();
    private readonly IngestService _service;

    public IngestServiceTests()
    {
        _service = new IngestService(new FakePlatformAdapters(), _orders, _outbox, _unitOfWork, _sender, NullLogger<IngestService>.Instance);
    }

    [Fact]
    public async Task An_unknown_platform_saves_nothing()
    {
        IngestOutcome outcome = await Ingest("foodpanda", GrabOrderSamples.NewOrder(OrderId));

        Assert.Equal(IngestOutcome.UnknownPlatform, outcome);
        Assert.Equal(0, _unitOfWork.Runs);
    }

    [Fact]
    public async Task An_unreadable_body_saves_nothing()
    {
        IngestOutcome outcome = await Ingest(Grab, "{not json");

        Assert.Equal(IngestOutcome.Unreadable, outcome);
        Assert.Equal(0, _unitOfWork.Runs);
    }

    /// <summary>
    /// A body that won't deserialize can be read in Sentry, next to the warning (architecture §8).
    /// </summary>
    [Fact]
    public async Task The_body_is_logged_even_when_unreadable()
    {
        CountingLogger<IngestService> logger = new();
        IngestService service = new(new FakePlatformAdapters(), _orders, _outbox, _unitOfWork, _sender, logger);

        await service.IngestAsync(Grab, "{not json", CancellationToken.None);

        Assert.Contains(logger.Information, message => message.Contains("{not json", StringComparison.Ordinal));
    }

    /// <summary>
    /// A support question about one order leads to its trace (architecture §8).
    /// </summary>
    [Fact]
    public async Task The_orders_key_is_put_on_the_current_span()
    {
        using var span = new Activity("webhook");
        span.Start();

        await Ingest(Grab, GrabOrderSamples.NewOrder(OrderId));

        Assert.Equal($"{Grab}:{OrderId}", span.GetTagItem(OrderKeyTag.Name));
    }

    [Fact]
    public async Task A_new_order_is_saved_with_its_message_in_one_transaction()
    {
        string body = GrabOrderSamples.NewOrder(OrderId);

        IngestOutcome outcome = await Ingest(Grab, body);

        Assert.Equal(IngestOutcome.Saved, outcome);
        Assert.Equal(1, _unitOfWork.Runs);
        Assert.Equal([body], _orders.Payloads[1]);
        OrderMessage expected = new(Grab, OrderId, GrabOrderSamples.ShortOrderNumber, ProcessingType.NewOrder);
        Assert.Equal([(1L, expected)], _outbox.Rows);
    }

    [Fact]
    public async Task The_same_new_order_again_is_already_stored()
    {
        await Ingest(Grab, GrabOrderSamples.NewOrder(OrderId));

        IngestOutcome outcome = await Ingest(Grab, GrabOrderSamples.NewOrder(OrderId));

        Assert.Equal(IngestOutcome.AlreadyStored, outcome);
        Assert.Single(_outbox.Rows);
    }

    [Fact]
    public async Task An_edit_restarts_the_order_and_adds_a_version()
    {
        await Ingest(Grab, GrabOrderSamples.NewOrder(OrderId));
        string edit = GrabOrderSamples.Edit(OrderId, teaQuantity: 2);

        IngestOutcome outcome = await Ingest(Grab, edit);

        Assert.Equal(IngestOutcome.Saved, outcome);
        Assert.Equal([1L], _orders.Restarted);
        Assert.Equal(edit, _orders.Payloads[1][1]);
        Assert.Equal(ProcessingType.Edit, _outbox.Rows[1].Message.ProcessingType);
    }

    [Fact]
    public async Task The_same_edit_again_is_already_stored()
    {
        await Ingest(Grab, GrabOrderSamples.NewOrder(OrderId));
        await Ingest(Grab, GrabOrderSamples.Edit(OrderId, teaQuantity: 2));

        IngestOutcome outcome = await Ingest(Grab, GrabOrderSamples.Edit(OrderId, teaQuantity: 2));

        Assert.Equal(IngestOutcome.AlreadyStored, outcome);
        Assert.Equal(2, _outbox.Rows.Count);
    }

    [Fact]
    public async Task An_edit_before_its_original_is_saved_as_a_new_order()
    {
        IngestOutcome outcome = await Ingest(Grab, GrabOrderSamples.Edit(OrderId, teaQuantity: 2));

        Assert.Equal(IngestOutcome.Saved, outcome);
        Assert.True(_orders.FirstVersionIsEdit[1]);
        Assert.Equal(ProcessingType.NewOrder, _outbox.Rows[0].Message.ProcessingType);
    }

    [Fact]
    public async Task The_original_after_its_edit_is_ignored()
    {
        await Ingest(Grab, GrabOrderSamples.Edit(OrderId, teaQuantity: 2));

        IngestOutcome outcome = await Ingest(Grab, GrabOrderSamples.NewOrder(OrderId));

        Assert.Equal(IngestOutcome.AlreadyStored, outcome);
        Assert.Single(_outbox.Rows);
    }

    [Fact]
    public async Task An_edit_racing_its_original_runs_again_as_an_edit()
    {
        _orders.AnotherCallSavesTheOrderFirst = true;
        string edit = GrabOrderSamples.Edit(OrderId, teaQuantity: 2);

        IngestOutcome outcome = await Ingest(Grab, edit);

        Assert.Equal(IngestOutcome.Saved, outcome);
        Assert.Equal(2, _unitOfWork.Runs);
        Assert.Equal(edit, _orders.Payloads[1][1]);
        Assert.Equal(ProcessingType.Edit, Assert.Single(_outbox.Rows).Message.ProcessingType);
    }

    [Fact]
    public async Task A_saved_order_sends_its_unsent_rows()
    {
        await Ingest(Grab, GrabOrderSamples.NewOrder(OrderId));

        Assert.Equal([$"{Grab}:{OrderId}"], _sender.SentFor);
    }

    [Fact]
    public async Task An_order_already_stored_sends_its_unsent_rows()
    {
        await Ingest(Grab, GrabOrderSamples.NewOrder(OrderId));

        await Ingest(Grab, GrabOrderSamples.NewOrder(OrderId));

        Assert.Equal(2, _sender.SentFor.Count);
    }

    [Fact]
    public async Task An_unreadable_order_sends_nothing()
    {
        await Ingest(Grab, "{not json");

        Assert.Empty(_sender.SentFor);
    }

    private async Task<IngestOutcome> Ingest(string platform, string body)
    {
        return await _service.IngestAsync(platform, body, TestContext.Current.CancellationToken);
    }
}
