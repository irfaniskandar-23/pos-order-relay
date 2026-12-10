using GrabOrders;
using Microsoft.Extensions.Options;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Core.Recovery;
using OrderPlane.UnitTests.Ingest;
using OrderPlane.UnitTests.Processing;
using Xunit;

namespace OrderPlane.UnitTests.Recovery;

/// <summary>
/// A health check closes the breaker on any answer, and reschedules on a 5xx or silence (ADR-0003 §9, M2 design).
/// </summary>
public sealed class HealthCheckServiceTests
{
    private const string Grab = "grab";

    private const string OrderId = "123-CYNKLPCVRN5";

    private static readonly DateTimeOffset _now = new(2026, 12, 10, 5, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset _seen = _now.AddSeconds(-5);

    private static readonly Guid _posStoreId = Guid.Parse("d3b07384-d9a0-4f5c-8b3e-2f5c6d7e8f9a");

    private readonly FakeProcessingRepository _repository = new();

    private readonly FakeBreakerRepository _breakers = new();

    private readonly FakePos _pos = new();

    private readonly FakePosKeys _keys = new();

    private readonly FakeUnitOfWork _unitOfWork = new();

    private readonly FakeOutboxRepository _outbox = new();

    private readonly FakeOutboxSender _sender = new();

    private readonly HealthCheckService _service;

    public HealthCheckServiceTests()
    {
        _repository.HealthCheckTarget = new HealthCheckTarget(100245, GrabOrderSamples.NewOrder(OrderId), _posStoreId, 1042);
        _breakers.State = OpenFor(TimeSpan.FromMinutes(10));
        _service = new HealthCheckService(
            _repository,
            _breakers,
            _unitOfWork,
            new FakePlatformAdapters(),
            _keys,
            _pos,
            _outbox,
            _sender,
            Options.Create(new ProcessorOptions()),
            new FixedTime(_now),
            new CountingLogger<HealthCheckService>());
    }

    [Fact]
    public async Task A_closed_breaker_needs_no_check()
    {
        _breakers.State = new BreakerState(false, null, null);

        Settlement settlement = await CheckAsync();

        Assert.Equal(Settlement.Complete, settlement);
        Assert.Empty(_pos.Calls);
        Assert.Empty(_breakers.Calls);
    }

    [Fact]
    public async Task An_order_without_a_saved_store_needs_no_check()
    {
        _repository.HealthCheckTarget = null;

        Settlement settlement = await CheckAsync();

        Assert.Equal(Settlement.Complete, settlement);
        Assert.Empty(_pos.Calls);
    }

    /// <summary>
    /// A 404 still proves the POS is answering, so it closes the breaker.
    /// </summary>
    [Theory]
    [InlineData(200)]
    [InlineData(404)]
    [InlineData(401)]
    public async Task Any_answer_closes_the_breaker(int statusCode)
    {
        _pos.FindAnswer = PosAnswer.Answered(statusCode, null, null, 20);

        Settlement settlement = await CheckAsync();

        Assert.Equal(Settlement.Complete, settlement);
        Assert.Equal(["find"], _pos.Calls);
        Assert.Equal(["close"], _breakers.Calls);
        Assert.Empty(_outbox.Rows);
    }

    [Fact]
    public async Task A_missing_key_closes_the_breaker_without_a_call()
    {
        _keys.Key = null;

        await CheckAsync();

        Assert.Empty(_pos.Calls);
        Assert.Equal(["close"], _breakers.Calls);
    }

    /// <summary>
    /// Ten minutes into the outage, the next check waits five (half), and one row carries it.
    /// </summary>
    [Fact]
    public async Task A_server_error_schedules_the_next_check()
    {
        _pos.FindAnswer = PosAnswer.Answered(503, null, "down", 20);

        Settlement settlement = await CheckAsync();

        DateTimeOffset next = _now.AddMinutes(5);
        OrderMessage healthCheck = new(Grab, OrderId, null, ProcessingType.HealthCheck);
        Assert.Equal(Settlement.Complete, settlement);
        Assert.Equal(["reschedule"], _breakers.Calls);
        Assert.Equal(next, _breakers.RecordedHealthCheckAt);
        Assert.Equal([(100245L, healthCheck)], _outbox.Rows);
        Assert.Equal([next], _outbox.ScheduledTimes);
        Assert.Equal(1, _unitOfWork.Runs);
        Assert.Equal([$"{Grab}:{OrderId}"], _sender.SentFor);
    }

    [Fact]
    public async Task No_answer_schedules_the_next_check_at_least_one_interval_away()
    {
        _breakers.State = OpenFor(TimeSpan.FromSeconds(30));
        _pos.FindAnswer = PosAnswer.NoAnswer(true, 10000);

        await CheckAsync();

        Assert.Equal(_now.AddMinutes(1), _breakers.RecordedHealthCheckAt);
        Assert.Single(_outbox.Rows);
    }

    [Fact]
    public async Task A_redelivered_check_writes_no_second_row()
    {
        _pos.FindAnswer = PosAnswer.NoAnswer(true, 10000);
        _breakers.Moves = false;

        Settlement settlement = await CheckAsync();

        Assert.Equal(Settlement.Complete, settlement);
        Assert.Empty(_outbox.Rows);
        Assert.Empty(_sender.SentFor);
    }

    [Fact]
    public async Task A_failed_send_leaves_the_message_for_its_lock()
    {
        _pos.FindAnswer = PosAnswer.NoAnswer(true, 10000);
        _sender.AllSent = false;

        Settlement settlement = await CheckAsync();

        Assert.Equal(Settlement.LeaveForLock, settlement);
    }

    private static BreakerState OpenFor(TimeSpan outage)
    {
        return new BreakerState(true, _now - outage, _seen);
    }

    private async Task<Settlement> CheckAsync()
    {
        ProcessingRequest request = new(Grab, OrderId, null, ProcessingType.HealthCheck);
        return await _service.CheckAsync(request, TestContext.Current.CancellationToken);
    }
}
