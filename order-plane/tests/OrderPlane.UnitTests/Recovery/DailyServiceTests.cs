using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Recovery;
using OrderPlane.UnitTests.Ingest;
using OrderPlane.UnitTests.Processing;
using Xunit;

namespace OrderPlane.UnitTests.Recovery;

/// <summary>
/// The daily run sweeps, releases one parked order per store, and alerts only when the check finds something (M2 design).
/// </summary>
public sealed class DailyServiceTests
{
    private const string Grab = "grab";

    /// <summary>
    /// 19:00 UTC on 10 December is 03:00 on 11 December in Malaysia, so the day checked is 10 December.
    /// </summary>
    private static readonly DateTimeOffset _now = new(2026, 12, 10, 19, 0, 0, TimeSpan.Zero);

    private readonly FakeRecoveryRepository _recovery = new();

    private readonly FakeUnitOfWork _unitOfWork = new();

    private readonly FakeOutboxRepository _outbox = new();

    private readonly FakeOutboxSender _sender = new();

    private readonly FakeAlerts _alerts = new();

    private readonly DailyService _service;

    public DailyServiceTests()
    {
        _service = new DailyService(
            _recovery,
            _unitOfWork,
            _outbox,
            _sender,
            _alerts,
            Options.Create(new DailyOptions()),
            Options.Create(new SweepOptions()),
            new FixedTime(_now),
            NullLogger<DailyService>.Instance);
    }

    [Fact]
    public async Task Nothing_found_raises_no_alert()
    {
        _recovery.Rates.Add(new StoreFailureRate(Grab, "store-1", 100, 2));

        await RunAsync();

        Assert.Empty(_alerts.Raised);
        Assert.Equal([_now.AddSeconds(-10)], _sender.SweptBefore);
    }

    [Fact]
    public async Task The_day_checked_is_yesterday_in_malaysia()
    {
        await RunAsync();

        DateTimeOffset from = new(2026, 12, 10, 0, 0, 0, TimeSpan.FromHours(8));
        Assert.Equal((from, from.AddDays(1)), _recovery.RateWindow);
    }

    [Fact]
    public async Task One_stuck_order_raises_the_alert()
    {
        _recovery.StuckCount = 1;

        await RunAsync();

        DailyCheckFindings findings = Assert.Single(_alerts.Raised);
        Assert.Equal(new DateOnly(2026, 12, 10), findings.Day);
        Assert.Equal(1, findings.StuckCount);
        Assert.Empty(findings.StoresAboveThreshold);
    }

    [Fact]
    public async Task A_store_above_the_threshold_raises_the_alert()
    {
        StoreFailureRate bad = new(Grab, "store-1", 10, 1);
        _recovery.Rates.Add(bad);
        _recovery.Rates.Add(new StoreFailureRate(Grab, "store-2", 100, 1));

        await RunAsync();

        DailyCheckFindings findings = Assert.Single(_alerts.Raised);
        Assert.Equal([bad], findings.StoresAboveThreshold);
    }

    [Fact]
    public async Task A_store_with_no_orders_raises_no_alert()
    {
        _recovery.Rates.Add(new StoreFailureRate(Grab, "store-1", 0, 0));

        await RunAsync();

        Assert.Empty(_alerts.Raised);
    }

    [Fact]
    public async Task Released_orders_get_a_row_each_and_are_sent()
    {
        _recovery.Parked.Add(new ReleasedOrder(7, Grab, "A-1", "GF-1"));

        await RunAsync();

        OrderMessage release = new(Grab, "A-1", "GF-1", ProcessingType.SetupRelease);
        Assert.Equal([(7L, release)], _outbox.Rows);
        Assert.Equal([$"{Grab}:A-1"], _sender.SentFor);
    }

    [Fact]
    public async Task A_failed_sweep_still_checks_then_throws()
    {
        _sender.AllSent = false;
        _recovery.StuckCount = 2;

        await Assert.ThrowsAsync<SweepFailedException>(RunAsync);

        Assert.Single(_alerts.Raised);
    }

    private async Task RunAsync()
    {
        await _service.RunAsync(TestContext.Current.CancellationToken);
    }
}
