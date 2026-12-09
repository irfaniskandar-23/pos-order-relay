using GrabOrders;
using PosApi;
using Xunit;

/// <summary>
/// An order goes from Grab's webhook through the queue to the mock POS, and ends with one result (ADR-0003 §6–7, S1).
/// </summary>
public class ProcessorTests(RunningSystem system)
{
    private readonly OrderFlow _flow = new(system);

    [Fact]
    public async Task A_new_order_reaches_the_pos_and_is_completed()
    {
        string storeId = await TestStores.AddAsync(system.App, OrderFlow.Ct);
        string orderId = OrderFlow.NewOrderId();

        await _flow.SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, GrabOrderSamples.Tea(1)));
        OrderResult result = await _flow.WaitForResultAsync(orderId);

        Assert.Equal("COMPLETED", result.Status);
        Assert.Null(result.ReasonCode);
        Assert.NotNull(result.PosOrderId);
        Assert.Equal("ANSWERED", result.PosCall);
        PosOrderDto inPos = await _flow.FindInPosAsync(orderId);
        Assert.Equal(result.PosOrderId, inPos.PosOrderId);
    }

    /// <summary>
    /// S4: an edit updates the POS order it already made, under the same number.
    /// </summary>
    [Fact]
    public async Task An_edit_updates_the_completed_pos_order()
    {
        string storeId = await TestStores.AddAsync(system.App, OrderFlow.Ct);
        string orderId = OrderFlow.NewOrderId();
        await _flow.SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, GrabOrderSamples.Tea(1)));
        OrderResult first = await _flow.WaitForResultAsync(orderId);
        Assert.Equal("COMPLETED", first.Status);

        await _flow.SendAsync(GrabOrderSamples.Edit(orderId, storeId, GrabOrderSamples.Tea(3)));
        OrderResult edited = await _flow.WaitForResultAsync(orderId);

        Assert.Equal("COMPLETED", edited.Status);
        Assert.Equal((short)2, edited.SyncedVersion);
        Assert.Equal(first.PosOrderId, edited.PosOrderId);
        PosOrderDto inPos = await _flow.FindInPosAsync(orderId);
        Assert.Equal(first.PosOrderId, inPos.PosOrderId);
        PosOrderLineDto line = Assert.Single(inPos.Lines);
        Assert.Equal(3, line.Quantity);
    }

    /// <summary>
    /// ADR-0003 action item 3: the POS saved a create without answering; the edit's 409 path leaves it holding the edit.
    /// </summary>
    [Fact]
    public async Task A_pos_that_saved_without_answering_gets_the_edit()
    {
        string storeId = await TestStores.AddAsync(system.App, OrderFlow.Ct);
        string orderId = OrderFlow.NewOrderId();
        SampleItem slow = new("ZZTMO1", 1, 100, "", false);
        await _flow.SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, slow));
        OrderResult timedOut = await _flow.WaitForResultAsync(orderId);
        Assert.Equal("TIMEOUT", timedOut.ReasonCode);

        await _flow.SendAsync(GrabOrderSamples.Edit(orderId, storeId, GrabOrderSamples.Tea(2)));
        OrderResult edited = await _flow.WaitForResultAsync(orderId);

        Assert.Equal("COMPLETED", edited.Status);
        Assert.Null(edited.ReasonCode);
        Assert.Equal("ALREADY_IN_POS", edited.ResultReasonCode);
        PosOrderDto inPos = await _flow.FindInPosAsync(orderId);
        Assert.Equal(edited.PosOrderId, inPos.PosOrderId);
        PosOrderLineDto line = Assert.Single(inPos.Lines);
        Assert.Equal(GrabOrderSamples.TeaCode, line.ItemCode);
        Assert.Equal(2, line.Quantity);
    }

    /// <summary>
    /// The edit waits out version 1's lease, then syncs; a resent webhook row may add an EDIT row (ADR-0003 §6).
    /// </summary>
    [Fact]
    public async Task An_edit_that_meets_a_held_lease_waits_its_turn()
    {
        string storeId = await TestStores.AddAsync(system.App, OrderFlow.Ct);
        string orderId = OrderFlow.NewOrderId();
        SampleItem slow = new("ZZTMO1", 1, 100, "", false);
        await _flow.SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, slow));
        await _flow.WaitForLeaseAsync(orderId);

        await _flow.SendAsync(GrabOrderSamples.Edit(orderId, storeId, GrabOrderSamples.Tea(2)));
        OrderResult edited = await _flow.WaitForResultAsync(orderId);

        Assert.Equal("COMPLETED", edited.Status);
        Assert.Equal((short)2, edited.SyncedVersion);
        Assert.Equal("ALREADY_IN_POS", edited.ResultReasonCode);
        PosOrderDto inPos = await _flow.FindInPosAsync(orderId);
        PosOrderLineDto line = Assert.Single(inPos.Lines);
        Assert.Equal(GrabOrderSamples.TeaCode, line.ItemCode);
        Assert.Equal(2, line.Quantity);
        IReadOnlyList<OutboxRow> edits = [.. (await _flow.ReadOutboxAsync(orderId)).Where(IsEdit)];
        Assert.True(edits.Count >= 2, $"Expected the webhook's EDIT and a reschedule, found {edits.Count}.");
        Assert.Contains(edits, IsRescheduled);
    }

    [Fact]
    public async Task A_pos_error_is_parked()
    {
        string storeId = await TestStores.AddAsync(system.App, OrderFlow.Ct);
        string orderId = OrderFlow.NewOrderId();
        SampleItem failing = new("ZZERR1", 1, 100, "", false);

        await _flow.SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, failing));
        OrderResult result = await _flow.WaitForResultAsync(orderId);

        Assert.Equal("RETRY_SCHEDULED", result.Status);
        Assert.Equal("POS_ERROR", result.ReasonCode);
        Assert.Equal("ANSWERED", result.PosCall);
        Assert.Equal((short)500, result.PosStatusCode);
    }

    [Fact]
    public async Task A_pos_timeout_is_parked()
    {
        string storeId = await TestStores.AddAsync(system.App, OrderFlow.Ct);
        string orderId = OrderFlow.NewOrderId();
        SampleItem slow = new("ZZTMO1", 1, 100, "", false);

        await _flow.SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, slow));
        OrderResult result = await _flow.WaitForResultAsync(orderId);

        Assert.Equal("RETRY_SCHEDULED", result.Status);
        Assert.Equal("TIMEOUT", result.ReasonCode);
        Assert.Equal("NO_ANSWER", result.PosCall);
    }

    [Fact]
    public async Task An_unknown_store_needs_setup()
    {
        string orderId = OrderFlow.NewOrderId();
        string unknownStore = $"T-{Guid.NewGuid():N}";

        await _flow.SendAsync(GrabOrderSamples.NewOrder(orderId, unknownStore, GrabOrderSamples.Tea(1)));
        OrderResult result = await _flow.WaitForResultAsync(orderId);

        Assert.Equal("REQUIRE_SETUP", result.Status);
        Assert.Equal("STORE_NOT_SET_UP", result.ReasonCode);
        Assert.Equal("NOT_CALLED", result.PosCall);
    }

    [Fact]
    public async Task An_order_with_add_ons_is_rejected()
    {
        string storeId = await TestStores.AddAsync(system.App, OrderFlow.Ct);
        string orderId = OrderFlow.NewOrderId();
        SampleItem withAddOn = GrabOrderSamples.Tea(1) with { HasAddOn = true };

        await _flow.SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, withAddOn));
        OrderResult result = await _flow.WaitForResultAsync(orderId);

        Assert.Equal("REJECTED", result.Status);
        Assert.Equal("MAPPING_FAILED", result.ReasonCode);
        Assert.Equal("NOT_CALLED", result.PosCall);
    }

    private static bool IsEdit(OutboxRow row)
    {
        return row.ProcessingType == "EDIT";
    }

    /// <summary>
    /// The webhook's row is due at once; the reschedule's waits for the lease (12 s locally).
    /// </summary>
    private static bool IsRescheduled(OutboxRow row)
    {
        return row.ScheduledAt >= row.CreatedAt.AddSeconds(5);
    }
}
