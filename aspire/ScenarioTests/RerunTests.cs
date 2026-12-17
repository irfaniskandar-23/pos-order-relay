using System.Text.Json;
using GrabOrders;
using PosApi;
using Xunit;

/// <summary>
/// M4's re-run end to end: the portal's selection and confirmation, the order plane's admin door, the POS and the audit log.
/// The portal runs as the pretend admin <c>dev-admin</c> in Development.
/// </summary>
public class RerunTests(RunningSystem system)
{
    private const int OrderCount = 3;

    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(60);

    private readonly OrderFlow _flow = new(system);

    private readonly RerunFlow _rerun = new(system);

    /// <summary>
    /// S8: a whole cause re-runs exactly the orders shown, each reaches the POS once, and each gets one audit entry.
    /// </summary>
    [Fact]
    public async Task S8_a_bulk_rerun_delivers_each_order_once_and_audits_it()
    {
        var posStoreId = Guid.NewGuid();
        string storeId = await TestStores.AddAsync(system.App, TestStores.DemoCustomer, posStoreId, OrderFlow.Ct);
        List<string> orderIds = [];
        for (int i = 0; i < OrderCount; i++)
        {
            string orderId = OrderFlow.NewOrderId();
            string payload = GrabOrderSamples.NewOrder(orderId, storeId, GrabOrderSamples.Tea(1));
            await _rerun.PlantFailedOrderAsync(orderId, storeId, posStoreId, TestStores.DemoCustomer, payload);
            orderIds.Add(orderId);
        }

        JsonElement selection = await _rerun.GetSelectionAsync(TestStores.DemoCustomer, posStoreId);
        Assert.Equal(OrderCount, selection.GetProperty("count").GetInt32());
        JsonElement orders = selection.GetProperty("orders");
        var selected = orders
            .EnumerateArray()
            .Select(order => order.GetProperty("platformOrderId").GetString())
            .ToHashSet();
        Assert.True(selected.SetEquals(orderIds));

        JsonElement report = await _rerun.RerunAsync(orders);
        Assert.Equal(OrderCount, report.GetProperty("queued").GetInt32());
        Assert.Equal(0, report.GetProperty("skipped").GetInt32());
        Guid batchId = report.GetProperty("batchId").GetGuid();

        foreach (string orderId in orderIds)
        {
            OrderResult result = await _flow.WaitForStatusAsync(orderId, "COMPLETED", _patience);
            PosOrderDto inPos = await _flow.FindInPosAsync(orderId);
            Assert.Equal(result.PosOrderId, inPos.PosOrderId);
            OrderCounts counts = await _flow.CountAsync(orderId);
            Assert.Equal(1, counts.Results);

            IReadOnlyList<AuditRow> audit = await _rerun.ReadAuditAsync(orderId);
            AuditRow entry = Assert.Single(audit);
            Assert.Equal(batchId, entry.BatchId);
            Assert.Equal("dev-admin", entry.UserId);
            Assert.Equal("QUEUED", entry.Outcome);
            Assert.Equal((short)1, entry.RerunNumber);
        }
    }
}
