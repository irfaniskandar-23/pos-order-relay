using GrabOrders;

namespace GrabSimulator;

/// <summary>
/// The simulator's commands: each sends one scenario and records its orders for the tally (ADR-0021).
/// </summary>
public sealed class Scenarios : IDisposable
{
    private const string Burst = "burst";

    private const string Resend = "resend";

    private const string Edit = "edit";

    private const string Invalid = "invalid";

    private const string PosError = "pos-error";

    private const int ResendCount = 3;

    /// <summary>
    /// About 3 webhooks a second, gentle on the free tiers (daily orders design).
    /// </summary>
    private static readonly TimeSpan _dailyPace = TimeSpan.FromMilliseconds(300);

    private static readonly TimeSpan _dailyRetryWait = TimeSpan.FromSeconds(15);

    private readonly SimulatorSettings _settings;

    private readonly TextWriter _output;

    private readonly HttpClient _orderPlaneHttp;

    private readonly HttpClient _mockPosHttp;

    private readonly GrabClient _grab;

    private readonly MockPosClient _mockPos;

    private readonly OrderRecord _record;

    private readonly ScenarioOrders _orders;

    public Scenarios(SimulatorSettings settings, TextWriter output)
    {
        _settings = settings;
        _output = output;
        _orderPlaneHttp = new HttpClient { BaseAddress = settings.OrderPlaneUrl };
        _mockPosHttp = new HttpClient { BaseAddress = settings.MockPosUrl };
        _grab = new GrabClient(_orderPlaneHttp, settings);
        _mockPos = new MockPosClient(_mockPosHttp, settings);
        _record = new OrderRecord(settings.RecordFile);
        _orders = new ScenarioOrders(settings.Stores);
    }

    public async Task<bool> ReadyAsync(CancellationToken cancellationToken)
    {
        ReadyCheck check = new(_orderPlaneHttp, _settings, _output);
        return await check.WaitAsync(cancellationToken);
    }

    /// <summary>
    /// A lunch rush, each order with the time the order plane took to save it (S1).
    /// </summary>
    public async Task BurstAsync(int count, CancellationToken cancellationToken)
    {
        string orders = Words.Counted(count, "order", "orders");
        string stores = Words.Counted(_settings.Stores.Count, "store", "stores");
        _output.WriteLine($"A lunch rush: {orders} to {stores}.");
        for (int number = 1; number <= count; number++)
        {
            PlannedOrder order = _orders.NewOrder();
            TimeSpan took = await SendAsync(order, Burst, true, order.Lines(), cancellationToken);
            int milliseconds = (int)took.TotalMilliseconds;
            string items = Words.Counted(order.Details.Items.Count, "item", "items");
            _output.WriteLine($"  {order.Details.OrderId} at {order.Details.StoreId}: {items}, saved in {milliseconds} ms");
        }
    }

    /// <summary>
    /// Grab sends again when it doesn't hear back; the POS still gets the order once (S3).
    /// </summary>
    public async Task ResendAsync(CancellationToken cancellationToken)
    {
        PlannedOrder order = _orders.NewOrder();
        for (int time = 1; time <= ResendCount; time++)
        {
            await SendAsync(order, Resend, true, order.Lines(), cancellationToken);
        }

        _output.WriteLine($"  {order.Details.OrderId}: sent {ResendCount} times, saved each time; the POS should hold it once");
    }

    /// <summary>
    /// Edits to 2 and 3 cups, then the 2-cup edit arrives late: the POS keeps 3 (S4).
    /// </summary>
    public async Task EditAsync(CancellationToken cancellationToken)
    {
        PlannedOrder oneCup = _orders.NewOrder([GrabOrderSamples.Tea(1)]);
        PlannedOrder twoCups = _orders.Edit(oneCup, [GrabOrderSamples.Tea(2)]);
        PlannedOrder threeCups = _orders.Edit(oneCup, [GrabOrderSamples.Tea(3)]);
        IReadOnlyList<PosLine> newest = threeCups.Lines();

        await SendAsync(oneCup, Edit, true, oneCup.Lines(), cancellationToken);
        await SendAsync(twoCups, Edit, true, twoCups.Lines(), cancellationToken);
        await SendAsync(threeCups, Edit, true, newest, cancellationToken);
        await SendAsync(twoCups, Edit, true, newest, cancellationToken);

        _output.WriteLine($"  {oneCup.Details.OrderId}: 1 cup, edits to 2 and 3 cups, then the 2-cup edit again; the POS should keep 3");
    }

    /// <summary>
    /// An order the processor can't map stays out of the POS, with its reason on the ops page (S5).
    /// </summary>
    public async Task InvalidAsync(CancellationToken cancellationToken)
    {
        PlannedOrder order = _orders.Invalid();
        await SendAsync(order, Invalid, false, [], cancellationToken);

        _output.WriteLine($"  {order.Details.OrderId}: has an add-on the POS can't take, so it stays out");
    }

    public async Task PosErrorAsync(int count, CancellationToken cancellationToken)
    {
        for (int number = 1; number <= count; number++)
        {
            PlannedOrder order = _orders.PosError();
            await SendAsync(order, PosError, false, [], cancellationToken);
            _output.WriteLine($"  {order.Details.OrderId}: item {ScenarioOrders.PosErrorItem}, which the mock POS always fails");
        }
    }

    /// <summary>
    /// While the POS is down, orders wait in the relay; they go through once it's back (S2).
    /// </summary>
    public async Task PosOutageAsync(bool on, CancellationToken cancellationToken)
    {
        await _mockPos.SetOutageAsync(on, cancellationToken);

        if (on)
        {
            _output.WriteLine($"The mock POS is down for customer {_settings.PosCustomerId}: new orders wait in the relay.");
        }
        else
        {
            _output.WriteLine($"The mock POS is back for customer {_settings.PosCustomerId}: waiting orders go through at the next health check.");
        }
    }

    /// <summary>
    /// The day's orders for every active merchant, recorded for <c>DemoData check-orders</c>.
    /// </summary>
    public async Task DailyAsync(DateOnly firstDay, string recordPath, CancellationToken cancellationToken)
    {
        DateOnly today = MalaysianDay.Of(DateTimeOffset.UtcNow);
        IReadOnlyList<DailyMerchant> merchants = DailyMerchants.ActiveOn(firstDay, today);
        DailyPlan plan = new();
        IReadOnlyList<DailyOrder> orders = plan.For(merchants, today);
        _output.WriteLine($"{orders.Count} orders for {merchants.Count} merchants on {today:yyyy-MM-dd} (Malaysia time).");

        DailySender sender = new(_grab, _dailyPace, _dailyRetryWait, _output);
        int webhooks = await sender.SendAsync(orders, cancellationToken);

        var sent = orders
            .Select(order => order.Expected)
            .ToList();
        await DailyRecord.WriteAsync(recordPath, sent, cancellationToken);
        _output.WriteLine($"Sent {orders.Count} orders in {webhooks} webhooks, counting resends and edits.");
    }

    public async Task<TallyResult> TallyAsync(CancellationToken cancellationToken)
    {
        Tally tally = new(_record, _mockPos, _settings.TallyWait, _output);
        return await tally.RunAsync(cancellationToken);
    }

    public void Clear()
    {
        _record.Clear();
        _output.WriteLine($"Started a new record: {_record.Path}");
    }

    public void Dispose()
    {
        _orderPlaneHttp.Dispose();
        _mockPosHttp.Dispose();
    }

    /// <summary>
    /// Records a webhook only once the order plane has saved it.
    /// </summary>
    private async Task<TimeSpan> SendAsync(PlannedOrder order, string scenario, bool shouldReachPos, IReadOnlyList<PosLine> expectedLines, CancellationToken cancellationToken)
    {
        TimeSpan took = await _grab.SendAsync(order, cancellationToken);
        SentOrder sent = new(order.Details.OrderId, order.Details.StoreId, scenario, shouldReachPos, expectedLines, DateTimeOffset.UtcNow);
        await _record.AddAsync(sent, cancellationToken);
        return took;
    }
}
