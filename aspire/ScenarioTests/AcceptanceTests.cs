using GrabOrders;
using PosApi;
using Xunit;

/// <summary>
/// The M1 exit scenarios S1, S3 and S4, each clause end to end (PRD §8, ADR-0003 §3).
/// </summary>
public class AcceptanceTests(RunningSystem system)
{
    /// <summary>
    /// S1's limit: Grab waits 10 seconds for the reply.
    /// </summary>
    private static readonly TimeSpan _replyLimit = TimeSpan.FromSeconds(10);

    private readonly OrderFlow _flow = new(system);

    /// <summary>
    /// S1: a valid order gets its reply within 10 seconds and makes exactly one POS order.
    /// </summary>
    [Fact]
    public async Task The_reply_comes_within_10_seconds_and_the_order_reaches_the_pos_once()
    {
        string storeId = await TestStores.AddAsync(system.App, OrderFlow.Ct);
        string orderId = OrderFlow.NewOrderId();

        TimeSpan reply = await _flow.SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, GrabOrderSamples.Tea(1)));
        OrderResult result = await _flow.WaitForVersionAsync(orderId, 1);

        Assert.True(reply < _replyLimit, $"The reply took {reply.TotalSeconds:F1} s.");
        Assert.Equal((short)201, result.PosStatusCode);
        Assert.Equal(new OrderCounts(1, 1, 1), await _flow.CountAsync(orderId));
        PosOrderDto inPos = await _flow.FindInPosAsync(orderId);
        Assert.Equal(result.PosOrderId, inPos.PosOrderId);
    }

    /// <summary>
    /// S3: Grab resends an order it already sent, and nothing new is stored, sent or called.
    /// </summary>
    [Fact]
    public async Task A_resent_order_makes_no_second_pos_order()
    {
        string storeId = await TestStores.AddAsync(system.App, OrderFlow.Ct);
        string orderId = OrderFlow.NewOrderId();
        string order = GrabOrderSamples.NewOrder(orderId, storeId, GrabOrderSamples.Tea(1));
        await _flow.SendAsync(order);
        OrderResult first = await _flow.WaitForVersionAsync(orderId, 1);

        await _flow.SendAsync(order);

        Assert.Equal(new OrderCounts(1, 1, 1), await _flow.CountAsync(orderId));
        OrderResult after = await _flow.WaitForResultAsync(orderId);
        Assert.Equal("COMPLETED", after.Status);
        PosOrderDto inPos = await _flow.FindInPosAsync(orderId);
        Assert.Equal(first.PosOrderId, inPos.PosOrderId);
    }

    /// <summary>
    /// S4: the same edit delivered twice is stored and synced once.
    /// </summary>
    [Fact]
    public async Task The_same_edit_sent_twice_is_synced_once()
    {
        string storeId = await TestStores.AddAsync(system.App, OrderFlow.Ct);
        string orderId = OrderFlow.NewOrderId();
        string editA = GrabOrderSamples.Edit(orderId, storeId, GrabOrderSamples.Tea(2));
        await _flow.SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, GrabOrderSamples.Tea(1)));
        await _flow.WaitForVersionAsync(orderId, 1);
        await _flow.SendAsync(editA);
        await _flow.WaitForVersionAsync(orderId, 2);

        await _flow.SendAsync(editA);

        Assert.Equal(new OrderCounts(2, 2, 2), await _flow.CountAsync(orderId));
        PosOrderDto inPos = await _flow.FindInPosAsync(orderId);
        PosOrderLineDto line = Assert.Single(inPos.Lines);
        Assert.Equal(2, line.Quantity);
    }

    /// <summary>
    /// S4: a late retry of an older edit bounces off the payload hash, so the POS keeps the newest.
    /// </summary>
    [Fact]
    public async Task A_late_retry_of_an_older_edit_leaves_the_newest_in_the_pos()
    {
        string storeId = await TestStores.AddAsync(system.App, OrderFlow.Ct);
        string orderId = OrderFlow.NewOrderId();
        string editA = GrabOrderSamples.Edit(orderId, storeId, GrabOrderSamples.Tea(2));
        string editB = GrabOrderSamples.Edit(orderId, storeId, GrabOrderSamples.Tea(3));
        await _flow.SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, GrabOrderSamples.Tea(1)));
        await _flow.WaitForVersionAsync(orderId, 1);
        await _flow.SendAsync(editA);
        await _flow.WaitForVersionAsync(orderId, 2);
        await _flow.SendAsync(editB);
        await _flow.WaitForVersionAsync(orderId, 3);

        await _flow.SendAsync(editA);

        Assert.Equal(new OrderCounts(3, 3, 3), await _flow.CountAsync(orderId));
        OrderResult after = await _flow.WaitForResultAsync(orderId);
        Assert.Equal((short)3, after.SyncedVersion);
        PosOrderDto inPos = await _flow.FindInPosAsync(orderId);
        PosOrderLineDto line = Assert.Single(inPos.Lines);
        Assert.Equal(3, line.Quantity);
    }
}
