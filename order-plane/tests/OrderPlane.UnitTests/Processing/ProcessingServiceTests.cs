using System.Diagnostics;
using GrabOrders;
using Microsoft.Extensions.Hosting;
using ErrorCatalog;
using Microsoft.Extensions.Options;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Core.Recovery;
using OrderPlane.Functions.Core.Rules;
using OrderPlane.UnitTests.Ingest;
using Xunit;

namespace OrderPlane.UnitTests.Processing;

/// <summary>
/// One run of ADR-0003 §6 for a new order, and the one result it writes (M1.11a design).
/// </summary>
public sealed class ProcessingServiceTests
{
    private const string Grab = "grab";

    private const string OrderId = "123-CYNKLPCVRN5";

    private static readonly DateTimeOffset _now = new(2026, 12, 8, 5, 0, 0, TimeSpan.Zero);

    private static readonly PosStoreRef _store = new(Guid.Parse("d3b07384-d9a0-4f5c-8b3e-2f5c6d7e8f9a"), 1042);

    private readonly FakeProcessingRepository _repository = new();

    private readonly FakeBreakerRepository _breakers = new();

    private readonly FakeRecoveryRepository _recovery = new();

    private readonly FakePos _pos = new();

    private readonly FakePosKeys _keys = new();

    private readonly FakeUnitOfWork _unitOfWork = new();

    private readonly FakeOutboxRepository _outbox = new();

    private readonly FakeOutboxSender _sender = new();

    private readonly CountingLogger<ProcessingService> _logger = new();

    private readonly ProcessorOptions _options = new();

    private readonly ProcessingService _service;

    public ProcessingServiceTests()
    {
        _repository.NextClaim = Claimed(GrabOrderSamples.NewOrder(OrderId));
        _repository.Store = _store;
        _service = new ProcessingService(
            _repository,
            _breakers,
            _recovery,
            _unitOfWork,
            new FakePlatformAdapters(),
            _keys,
            _pos,
            _outbox,
            _sender,
            Options.Create(_options),
            Options.Create(new SweepOptions()),
            new FixedTime(_now),
            _logger);
    }

    /// <summary>
    /// A support question about one order leads to its trace (architecture §8).
    /// </summary>
    [Fact]
    public async Task The_orders_key_is_put_on_the_current_span()
    {
        using var span = new Activity("processor");
        span.Start();

        await ProcessAsync();

        Assert.Equal($"{Grab}:{OrderId}", span.GetTagItem(OrderKeyTag.Name));
    }

    /// <summary>
    /// The service owns the transaction; the repository never commits (order-plane rules 4 and 7).
    /// </summary>
    [Fact]
    public async Task The_result_is_written_in_one_transaction()
    {
        await ProcessAsync();

        Assert.Equal(1, _unitOfWork.Runs);
        Assert.Single(_repository.Writes);
    }

    [Fact]
    public async Task A_created_order_is_completed_with_its_pos_number()
    {
        Settlement settlement = await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.Equal(Settlement.Complete, settlement);
        Assert.Equal(OrderStatus.Completed, write.Status);
        Assert.Null(write.ReasonCode);
        Assert.Equal(123456, write.PosOrderId);
        Assert.Equal(_store, write.Store);
        Assert.Equal((short)3, write.AttemptNumber);
        Assert.Equal("grab:123-CYNKLPCVRN5:v1:r0", write.IdempotencyKey);
        Assert.Equal("grab:123-CYNKLPCVRN5:v1:r0", _pos.CreateKey);
        Assert.Null(write.NextTryAt);
    }

    [Fact]
    public async Task No_store_is_require_setup_without_a_pos_call()
    {
        _repository.Store = null;

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.Equal(OrderStatus.RequireSetup, write.Status);
        Assert.Equal(ReasonCodes.StoreNotSetUp, write.ReasonCode);
        AssertTheCatalogListsOnly(write);
        Assert.Null(write.Store);
        Assert.Equal(PosCall.NotCalled, write.Call);
        Assert.Null(write.AttemptNumber);
        Assert.Null(write.IdempotencyKey);
        Assert.Empty(_pos.Calls);
    }

    [Fact]
    public async Task A_refused_mapping_is_rejected_with_its_reason()
    {
        _repository.NextClaim = Claimed("[]");

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.Equal(OrderStatus.Rejected, write.Status);
        Assert.Equal(ReasonCodes.MappingFailed, write.ReasonCode);
        AssertTheCatalogListsOnly(write);
        Assert.False(string.IsNullOrWhiteSpace(write.ErrorDetail));
        Assert.Equal(_store, write.Store);
        Assert.Empty(_pos.Calls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task A_missing_key_is_require_setup(string? key)
    {
        _keys.Key = key;

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.Equal(OrderStatus.RequireSetup, write.Status);
        Assert.Equal(ReasonCodes.PosKeyMissing, write.ReasonCode);
        AssertTheCatalogListsOnly(write);
        Assert.Equal(_store, write.Store);
        Assert.Empty(_pos.Calls);
    }

    /// <summary>
    /// Try 3 waits 4 minutes, give or take a fifth (M2 design).
    /// </summary>
    [Fact]
    public async Task A_pos_error_is_parked_with_backoff_and_jitter()
    {
        _pos.CreateAnswer = PosAnswer.Answered(500, null, """{"error":"busy"}""", 40);

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.Equal(OrderStatus.RetryScheduled, write.Status);
        Assert.InRange(write.NextTryAt!.Value, _now.AddMinutes(3.2), _now.AddMinutes(4.8));
        Assert.Equal("""{"error":"busy"}""", write.ErrorDetail);
        Assert.Equal(500, write.StatusCode);
    }

    /// <summary>
    /// The retry is a scheduled outbox row in the result's transaction, then sent (ADR-0003 §5).
    /// </summary>
    [Fact]
    public async Task A_parked_order_writes_and_sends_its_retry()
    {
        _pos.CreateAnswer = PosAnswer.Answered(500, null, "busy", 40);

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        OrderMessage retry = new(Grab, OrderId, null, ProcessingType.Retry);
        Assert.Equal([(100245L, retry)], _outbox.Rows);
        Assert.Equal([write.NextTryAt], _outbox.ScheduledTimes);
        Assert.Equal(1, _unitOfWork.Runs);
        Assert.Equal([$"{Grab}:{OrderId}"], _sender.SentFor);
    }

    [Fact]
    public async Task The_last_failed_try_fails_the_order_without_a_retry()
    {
        _repository.NextClaim = Claimed(GrabOrderSamples.NewOrder(OrderId), null, 4);
        _pos.CreateAnswer = PosAnswer.NoAnswer(true, 10000);

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.Equal(OrderStatus.Failed, write.Status);
        Assert.Equal(ReasonCodes.Timeout, write.ReasonCode);
        Assert.Equal((short)5, write.AttemptNumber);
        Assert.Null(write.NextTryAt);
        Assert.Empty(_outbox.Rows);
    }

    [Fact]
    public async Task A_completed_order_writes_no_retry()
    {
        await ProcessAsync();

        Assert.Empty(_outbox.Rows);
    }

    [Fact]
    public async Task A_lost_lease_writes_no_retry()
    {
        _repository.WriteSucceeds = false;
        _pos.CreateAnswer = PosAnswer.Answered(500, null, "busy", 40);

        await ProcessAsync();

        Assert.Empty(_outbox.Rows);
    }

    /// <summary>
    /// An open breaker parks the order until just after the next health check, without a try (ADR-0003 §9).
    /// </summary>
    [Fact]
    public async Task An_open_breaker_parks_the_order_without_calling_the_pos()
    {
        DateTimeOffset healthCheckAt = _now.AddMinutes(2);
        _breakers.State = new BreakerState(true, _now.AddMinutes(-3), healthCheckAt);

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.Equal(OrderStatus.RetryScheduled, write.Status);
        Assert.Equal(ReasonCodes.PosUnavailable, write.ReasonCode);
        AssertTheCatalogListsOnly(write);
        Assert.Equal(PosCall.NotCalled, write.Call);
        Assert.Null(write.AttemptNumber);
        Assert.InRange(write.NextTryAt!.Value, healthCheckAt, healthCheckAt.AddMinutes(1));
        Assert.Empty(_pos.Calls);
        Assert.Empty(_breakers.Calls);
        OrderMessage retry = new(Grab, OrderId, null, ProcessingType.Retry);
        Assert.Equal([(100245L, retry)], _outbox.Rows);
    }

    [Fact]
    public async Task An_open_breaker_never_fails_the_order_on_its_last_try()
    {
        _repository.NextClaim = Claimed(GrabOrderSamples.NewOrder(OrderId), null, 4);
        _breakers.State = new BreakerState(true, _now.AddMinutes(-3), _now.AddMinutes(2));

        await ProcessAsync();

        Assert.Equal(OrderStatus.RetryScheduled, Assert.Single(_repository.Writes).Status);
    }

    [Fact]
    public async Task A_store_without_a_breaker_row_counts_as_closed()
    {
        _breakers.State = null;

        await ProcessAsync();

        Assert.Equal(OrderStatus.Completed, Assert.Single(_repository.Writes).Status);
        Assert.Equal(["create"], _pos.Calls);
    }

    [Fact]
    public async Task A_success_records_the_pos_as_up()
    {
        await ProcessAsync();

        Assert.Equal(["up"], _breakers.Calls);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(422)]
    [InlineData(429)]
    public async Task A_refusal_leaves_the_breaker_alone(int statusCode)
    {
        _pos.CreateAnswer = PosAnswer.Answered(statusCode, null, "{}", 40);

        await ProcessAsync();

        Assert.Empty(_breakers.Calls);
    }

    [Fact]
    public async Task A_pos_error_counts_as_down_without_opening()
    {
        _pos.CreateAnswer = PosAnswer.Answered(503, null, "down", 40);

        await ProcessAsync();

        Assert.Equal(["down"], _breakers.Calls);
        Assert.Single(_outbox.Rows);
    }

    /// <summary>
    /// Only the run that opened the breaker writes the first health check, so there is exactly one (M2 design).
    /// </summary>
    [Fact]
    public async Task The_run_that_opens_the_breaker_writes_the_first_health_check()
    {
        _pos.CreateAnswer = PosAnswer.NoAnswer(true, 10000);
        _breakers.OpensOnDown = true;

        await ProcessAsync();

        OrderMessage retry = new(Grab, OrderId, null, ProcessingType.Retry);
        OrderMessage healthCheck = new(Grab, OrderId, null, ProcessingType.HealthCheck);
        Assert.Equal([(100245L, retry), (100245L, healthCheck)], _outbox.Rows);
        Assert.Equal(_now.AddMinutes(1), _outbox.ScheduledTimes[1]);
        Assert.Equal(_now.AddMinutes(1), _breakers.RecordedHealthCheckAt);
        Assert.Equal(1, _logger.Warnings);
    }

    [Fact]
    public async Task No_store_leaves_every_breaker_alone()
    {
        _repository.Store = null;

        await ProcessAsync();

        Assert.Empty(_breakers.Calls);
    }

    /// <summary>
    /// The releases commit with the completion, and each released order's row goes out after it (M2 design).
    /// </summary>
    [Fact]
    public async Task A_completion_releases_the_stores_parked_orders()
    {
        _recovery.Parked.Add(new ReleasedOrder(7, Grab, "A-1", "GF-1"));
        _recovery.Parked.Add(new ReleasedOrder(8, Grab, "A-2", null));

        await ProcessAsync();

        Assert.Equal([_store.PosStoreId], _recovery.ReleasedFor);
        OrderMessage first = new(Grab, "A-1", "GF-1", ProcessingType.SetupRelease);
        OrderMessage second = new(Grab, "A-2", null, ProcessingType.SetupRelease);
        Assert.Equal([(7L, first), (8L, second)], _outbox.Rows);
        Assert.Equal([null, null], _outbox.ScheduledTimes);
        Assert.Equal(1, _unitOfWork.Runs);
        Assert.Equal([$"{Grab}:{OrderId}", $"{Grab}:A-1", $"{Grab}:A-2"], _sender.SentFor);
    }

    [Fact]
    public async Task A_parked_result_releases_nothing()
    {
        _recovery.Parked.Add(new ReleasedOrder(7, Grab, "A-1", null));
        _pos.CreateAnswer = PosAnswer.Answered(500, null, "busy", 40);

        await ProcessAsync();

        Assert.Empty(_recovery.ReleasedFor);
    }

    [Fact]
    public async Task A_lost_lease_releases_nothing()
    {
        _repository.WriteSucceeds = false;

        await ProcessAsync();

        Assert.Empty(_recovery.ReleasedFor);
    }

    [Fact]
    public async Task The_end_of_run_sweep_leaves_young_rows_to_their_writers()
    {
        await _service.SweepLeftoversAsync(TestContext.Current.CancellationToken);

        Assert.Equal([_now.AddSeconds(-10)], _sender.SweptBefore);
    }

    [Fact]
    public async Task A_429_waits_for_retry_after_plus_up_to_a_fifth()
    {
        _pos.CreateAnswer = PosAnswer.Answered(429, null, null, 40) with { RetryAfter = TimeSpan.FromSeconds(30) };

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.InRange(write.NextTryAt!.Value, _now.AddSeconds(30), _now.AddSeconds(36));
        Assert.Null(write.AttemptNumber);
    }

    [Fact]
    public async Task A_429_with_a_date_waits_until_about_that_date()
    {
        DateTimeOffset later = _now.AddMinutes(2);
        _pos.CreateAnswer = PosAnswer.Answered(429, null, null, 40) with { RetryAt = later };

        await ProcessAsync();

        Assert.InRange(Assert.Single(_repository.Writes).NextTryAt!.Value, later, _now.AddMinutes(2.4));
    }

    [Fact]
    public async Task An_error_body_is_cut_to_2000_characters()
    {
        _pos.CreateAnswer = PosAnswer.Answered(500, null, new string('x', 5000), 40);

        await ProcessAsync();

        Assert.Equal(2000, Assert.Single(_repository.Writes).ErrorDetail!.Length);
    }

    [Theory]
    [InlineData(ClaimState.NotDue)]
    [InlineData(ClaimState.NotFound)]
    public async Task Not_due_and_missing_orders_complete_without_writing(ClaimState state)
    {
        _repository.NextClaim = new Claim(null, state, null);

        Settlement settlement = await ProcessAsync();

        Assert.Equal(Settlement.Complete, settlement);
        Assert.Empty(_repository.Writes);
        Assert.Empty(_pos.Calls);
    }

    /// <summary>
    /// The message waits its turn through the outbox, keeping its type (ADR-0003 §6, step 1; M1.12b design).
    /// </summary>
    [Fact]
    public async Task A_held_lease_reschedules_the_message()
    {
        _repository.NextClaim = new Claim(null, ClaimState.LeaseHeld, new HeldLease(7, _now.AddSeconds(30)));

        Settlement settlement = await ProcessEditAsync();

        OrderMessage expected = new(Grab, OrderId, "GF-123", ProcessingType.Edit);
        Assert.Equal([(7L, expected)], _outbox.Rows);
        Assert.Equal([_now.AddSeconds(31)], _outbox.ScheduledTimes);
        Assert.Equal(1, _unitOfWork.Runs);
        Assert.Equal([$"{Grab}:{OrderId}"], _sender.SentFor);
        Assert.Empty(_repository.Writes);
        Assert.Empty(_pos.Calls);
        Assert.Equal(Settlement.Complete, settlement);
    }

    [Fact]
    public async Task A_held_lease_whose_send_fails_is_left_for_the_lock()
    {
        _repository.NextClaim = new Claim(null, ClaimState.LeaseHeld, new HeldLease(7, _now.AddSeconds(30)));
        _sender.AllSent = false;

        Settlement settlement = await ProcessEditAsync();

        Assert.Single(_outbox.Rows);
        Assert.Equal(Settlement.LeaveForLock, settlement);
    }

    [Fact]
    public async Task A_lease_already_past_is_still_rescheduled_after_it()
    {
        _repository.NextClaim = new Claim(null, ClaimState.LeaseHeld, new HeldLease(7, _now.AddSeconds(-5)));

        Settlement settlement = await ProcessEditAsync();

        Assert.Equal([_now.AddSeconds(-4)], _outbox.ScheduledTimes);
        Assert.Equal(Settlement.Complete, settlement);
    }

    [Fact]
    public async Task A_write_that_lost_its_lease_still_completes_the_message()
    {
        _repository.WriteSucceeds = false;

        Settlement settlement = await ProcessAsync();

        Assert.Equal(Settlement.Complete, settlement);
        Assert.Equal(1, _logger.Warnings);
    }

    [Fact]
    public async Task A_synced_order_is_updated_not_created()
    {
        _repository.NextClaim = Claimed(GrabOrderSamples.NewOrder(OrderId), 90043);
        _pos.UpdateAnswer = PosAnswer.Answered(200, 90043, null, 50);

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.Equal(["update"], _pos.Calls);
        Assert.Equal(90043, _pos.UpdatedPosOrderId);
        Assert.Equal("grab:123-CYNKLPCVRN5:v1:r0", _pos.UpdateKey);
        Assert.Equal(OrderStatus.Completed, write.Status);
        Assert.Null(write.ReasonCode);
        Assert.Equal(90043, write.PosOrderId);
        Assert.Equal("grab:123-CYNKLPCVRN5:v1:r0", write.IdempotencyKey);
    }

    [Fact]
    public async Task A_409_is_looked_up_and_updated()
    {
        _pos.CreateAnswer = Conflict();

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.Equal(["create", "find", "update"], _pos.Calls);
        Assert.Equal(123456, _pos.UpdatedPosOrderId);
        Assert.Equal("grab:123-CYNKLPCVRN5:v1:r0:update", _pos.UpdateKey);
        Assert.Equal(OrderStatus.Completed, write.Status);
        Assert.Equal(ReasonCodes.AlreadyInPos, write.ReasonCode);
        var catalog = Catalog.Load();
        CatalogEntry alreadyInPos = catalog.Find(ReasonCodes.AlreadyInPos);
        Assert.Empty(alreadyInPos.Statuses);
        Assert.Equal(123456, write.PosOrderId);
        Assert.Equal(200, write.StatusCode);
        Assert.Equal("grab:123-CYNKLPCVRN5:v1:r0", write.IdempotencyKey);
        Assert.Equal((short)3, write.AttemptNumber);
    }

    [Fact]
    public async Task A_409_run_counts_all_three_calls_in_its_duration()
    {
        _pos.CreateAnswer = Conflict();

        await ProcessAsync();

        Assert.Equal(100, Assert.Single(_repository.Writes).DurationMs);
    }

    [Fact]
    public async Task A_409_whose_update_fails_takes_the_updates_answer()
    {
        _pos.CreateAnswer = Conflict();
        _pos.UpdateAnswer = PosAnswer.Answered(500, null, "down", 10);

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.Equal(OrderStatus.RetryScheduled, write.Status);
        Assert.Equal(ReasonCodes.PosError, write.ReasonCode);
        Assert.Equal(500, write.StatusCode);
        Assert.Null(write.PosOrderId);
    }

    [Fact]
    public async Task A_409_whose_update_times_out_is_a_timeout()
    {
        _pos.CreateAnswer = Conflict();
        _pos.UpdateAnswer = PosAnswer.NoAnswer(true, 10);

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.Equal(OrderStatus.RetryScheduled, write.Status);
        Assert.Equal(ReasonCodes.Timeout, write.ReasonCode);
        Assert.Equal(PosCall.NoAnswer, write.Call);
        Assert.Equal((short)3, write.AttemptNumber);
        Assert.Equal("grab:123-CYNKLPCVRN5:v1:r0", write.IdempotencyKey);
    }

    [Fact]
    public async Task A_409_whose_lookup_finds_nothing_is_a_pos_error()
    {
        _pos.CreateAnswer = Conflict();
        _pos.FindAnswer = PosAnswer.Answered(404, null, "", 10);

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.Equal(["create", "find"], _pos.Calls);
        Assert.Equal(OrderStatus.RetryScheduled, write.Status);
        Assert.Equal(ReasonCodes.PosError, write.ReasonCode);
    }

    [Fact]
    public async Task A_409_whose_lookup_is_refused_is_a_pos_error()
    {
        _pos.CreateAnswer = Conflict();
        _pos.FindAnswer = PosAnswer.Answered(400, null, "bad id", 10);

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.Equal(["create", "find"], _pos.Calls);
        Assert.Equal(OrderStatus.RetryScheduled, write.Status);
        Assert.Equal(ReasonCodes.PosError, write.ReasonCode);
    }

    [Fact]
    public async Task A_lookup_without_a_pos_number_is_a_pos_error()
    {
        _pos.CreateAnswer = Conflict();
        _pos.FindAnswer = PosAnswer.Answered(200, null, "{}", 10);

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.Equal(["create", "find"], _pos.Calls);
        Assert.Equal(OrderStatus.RetryScheduled, write.Status);
        Assert.Equal(ReasonCodes.PosError, write.ReasonCode);
    }

    [Fact]
    public async Task An_update_answering_another_number_is_a_pos_error()
    {
        _repository.NextClaim = Claimed(GrabOrderSamples.NewOrder(OrderId), 90043);
        _pos.UpdateAnswer = PosAnswer.Answered(200, 123456, null, 50);

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.Equal(OrderStatus.RetryScheduled, write.Status);
        Assert.Equal(ReasonCodes.PosError, write.ReasonCode);
        Assert.Null(write.PosOrderId);
        Assert.Contains("90043", write.ErrorDetail);
        Assert.Contains("123456", write.ErrorDetail);
    }

    /// <summary>
    /// The catalog lists exactly this write's status for its reason, so the portal's reason filter fits (ADR-0024 §3).
    /// </summary>
    private static void AssertTheCatalogListsOnly(ResultWrite write)
    {
        var catalog = Catalog.Load();
        CatalogEntry entry = catalog.Find(write.ReasonCode!);
        string[] expected = [CodeConverter<OrderStatus>.ToCode(write.Status)];
        Assert.Equal(expected, entry.Statuses);
    }

    private static PosAnswer Conflict()
    {
        return PosAnswer.Answered(409, null, "{}", 30);
    }

    private static Claim Claimed(string rawPayload)
    {
        return Claimed(rawPayload, null);
    }

    private static Claim Claimed(string rawPayload, int? posOrderId)
    {
        return Claimed(rawPayload, posOrderId, 2);
    }

    private static Claim Claimed(string rawPayload, int? posOrderId, short attemptCount)
    {
        ClaimedOrder order = new(100245, 1, rawPayload, GrabOrderSamples.StoreId, attemptCount, 0, _now.AddSeconds(45), posOrderId);
        return new Claim(order, ClaimState.Claimed, null);
    }

    private async Task<Settlement> ProcessAsync()
    {
        ProcessingRequest request = new(Grab, OrderId, null, ProcessingType.NewOrder);
        return await _service.ProcessAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<Settlement> ProcessEditAsync()
    {
        ProcessingRequest request = new(Grab, OrderId, "GF-123", ProcessingType.Edit);
        return await _service.ProcessAsync(request, TestContext.Current.CancellationToken);
    }
}
