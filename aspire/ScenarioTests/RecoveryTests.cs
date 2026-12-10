using System.Text.Json;
using GrabOrders;
using PosApi;
using Xunit;

/// <summary>
/// M2's recovery end to end: retries, the breaker, setup release, the sweep and the daily check (ADR-0003 §7–10).
/// The AppHost shortens every wait to seconds.
/// </summary>
public class RecoveryTests(RunningSystem system)
{
    /// <summary>
    /// The switch tests' own customers, so a switch never touches another test (M2 design).
    /// </summary>
    private const int OutageCustomer = 2001;

    private const int ExpiredKeyCustomer = 2002;

    private const string PosOutage = "pos-outage";

    private const string ExpiredKey = "expired-key";

    /// <summary>
    /// Room for three tries, a breaker opening and health checks at the AppHost's numbers.
    /// </summary>
    private static readonly TimeSpan _recoveryPatience = TimeSpan.FromSeconds(60);

    private readonly OrderFlow _flow = new(system);

    private readonly RecoveryFlow _recovery = new(system);

    /// <summary>
    /// S2: the breaker opens after 5 failures, the rest wait without using attempts, and all complete once it's back.
    /// </summary>
    [Fact]
    public async Task S2_an_outage_waits_and_every_order_reaches_the_pos_once()
    {
        string storeId = await TestStores.AddAsync(system.App, OutageCustomer, OrderFlow.Ct);
        List<string> orderIds = [];
        for (int i = 0; i < 6; i++)
        {
            orderIds.Add(OrderFlow.NewOrderId());
        }

        await _recovery.SetSwitchAsync(PosOutage, true, OutageCustomer);
        try
        {
            foreach (string orderId in orderIds)
            {
                await _flow.SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, GrabOrderSamples.Tea(1)));
            }

            await WaitForBreakerAsync(orderIds);
        }
        finally
        {
            await _recovery.SetSwitchAsync(PosOutage, false, OutageCustomer);
        }

        foreach (string orderId in orderIds)
        {
            OrderResult result = await _flow.WaitForStatusAsync(orderId, "COMPLETED", _recoveryPatience);
            PosOrderDto inPos = await _flow.FindInPosAsync(orderId, OutageCustomer);
            Assert.Equal(result.PosOrderId, inPos.PosOrderId);
        }
    }

    [Fact]
    public async Task An_order_the_pos_keeps_failing_ends_failed()
    {
        string storeId = await TestStores.AddAsync(system.App, OrderFlow.Ct);
        string orderId = OrderFlow.NewOrderId();
        SampleItem failing = new("ZZERR1", 1, 100, "", false);

        await _flow.SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, failing));
        OrderResult result = await _flow.WaitForStatusAsync(orderId, "FAILED", _recoveryPatience);

        Assert.Equal("POS_ERROR", result.ReasonCode);
        OrderCounts counts = await _flow.CountAsync(orderId);
        Assert.Equal(3, counts.Results);
    }

    /// <summary>
    /// S5: the POS refuses an item it doesn't know, so retrying can't help.
    /// </summary>
    [Fact]
    public async Task S5_an_unmapped_item_is_rejected_on_the_first_try()
    {
        string storeId = await TestStores.AddAsync(system.App, OrderFlow.Ct);
        string orderId = OrderFlow.NewOrderId();
        SampleItem unknown = new("ZZBAD1", 1, 100, "", false);

        await _flow.SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, unknown));
        OrderResult result = await _flow.WaitForResultAsync(orderId);

        Assert.Equal("REJECTED", result.Status);
        Assert.Equal("POS_REJECTED", result.ReasonCode);
        Assert.Equal((short)422, result.PosStatusCode);
        OrderCounts counts = await _flow.CountAsync(orderId);
        Assert.Equal(1, counts.Results);
    }

    [Fact]
    public async Task An_expired_key_parks_an_order_until_another_completes()
    {
        string storeId = await TestStores.AddAsync(system.App, ExpiredKeyCustomer, OrderFlow.Ct);
        string parkedId = OrderFlow.NewOrderId();
        await _recovery.SetSwitchAsync(ExpiredKey, true, ExpiredKeyCustomer);
        try
        {
            await _flow.SendAsync(GrabOrderSamples.NewOrder(parkedId, storeId, GrabOrderSamples.Tea(1)));
            OrderResult parked = await _flow.WaitForStatusAsync(parkedId, "REQUIRE_SETUP", _recoveryPatience);
            Assert.Equal("POS_KEY_REFUSED", parked.ReasonCode);
        }
        finally
        {
            await _recovery.SetSwitchAsync(ExpiredKey, false, ExpiredKeyCustomer);
        }

        string nextId = OrderFlow.NewOrderId();
        await _flow.SendAsync(GrabOrderSamples.NewOrder(nextId, storeId, GrabOrderSamples.Tea(1)));
        await _flow.WaitForStatusAsync(nextId, "COMPLETED", _recoveryPatience);

        OrderResult released = await _flow.WaitForStatusAsync(parkedId, "COMPLETED", _recoveryPatience);
        PosOrderDto inPos = await _flow.FindInPosAsync(parkedId, ExpiredKeyCustomer);
        Assert.Equal(released.PosOrderId, inPos.PosOrderId);
    }

    /// <summary>
    /// S1: a row whose send failed goes out with the next processor run's sweep, and its order completes.
    /// </summary>
    [Fact]
    public async Task S1_sweep_sends_a_row_whose_send_failed()
    {
        string storeId = await TestStores.AddAsync(system.App, OrderFlow.Ct);
        string strandedId = OrderFlow.NewOrderId();
        await _recovery.PlantUnsentOrderAsync(strandedId, storeId, GrabOrderSamples.NewOrder(strandedId, storeId, GrabOrderSamples.Tea(1)));

        string nextId = OrderFlow.NewOrderId();
        await _flow.SendAsync(GrabOrderSamples.NewOrder(nextId, storeId, GrabOrderSamples.Tea(1)));

        await _flow.WaitForStatusAsync(strandedId, "COMPLETED", _recoveryPatience);
    }

    /// <summary>
    /// S7's check: a Stuck order makes the daily run send its alert message (ORD-6).
    /// </summary>
    [Fact]
    public async Task S7_the_daily_run_alerts_on_a_stuck_order()
    {
        string storeId = await TestStores.AddAsync(system.App, OrderFlow.Ct);
        string orderId = OrderFlow.NewOrderId();
        await _flow.SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, GrabOrderSamples.Tea(1)));
        await _flow.WaitForStatusAsync(orderId, "COMPLETED", _recoveryPatience);
        await _recovery.MakeStuckAsync(orderId);

        await _recovery.RunDailyAsync();
        JsonElement alert = await _recovery.WaitForAlertAsync(1);

        Assert.True(alert.GetProperty("stuckCount").GetInt32() >= 1);
    }

    /// <summary>
    /// The breaker is open once an order waits as POS_UNAVAILABLE.
    /// </summary>
    private async Task WaitForBreakerAsync(IReadOnlyList<string> orderIds)
    {
        DateTimeOffset giveUpAt = DateTimeOffset.UtcNow + _recoveryPatience;
        while (DateTimeOffset.UtcNow < giveUpAt)
        {
            foreach (string orderId in orderIds)
            {
                OrderResult? result = await _flow.ReadAsync(orderId);
                if (result?.ReasonCode == "POS_UNAVAILABLE")
                {
                    return;
                }
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), OrderFlow.Ct);
        }

        Assert.Fail($"No order waited as POS_UNAVAILABLE within {_recoveryPatience.TotalSeconds} s.");
    }
}
