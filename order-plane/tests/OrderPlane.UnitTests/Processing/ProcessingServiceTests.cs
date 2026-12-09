using GrabOrders;
using Microsoft.Extensions.Options;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Processing;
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

    private readonly FakePos _pos = new();

    private readonly FakePosKeys _keys = new();

    private readonly FakeUnitOfWork _unitOfWork = new();

    private readonly CountingLogger<ProcessingService> _logger = new();

    private readonly ProcessorOptions _options = new();

    private readonly ProcessingService _service;

    public ProcessingServiceTests()
    {
        _repository.NextClaim = Claimed(GrabOrderSamples.NewOrder(OrderId));
        _repository.Store = _store;
        _service = new ProcessingService(
            _repository,
            _unitOfWork,
            new FakePlatformAdapters(),
            _keys,
            _pos,
            Options.Create(_options),
            new FixedTime(_now),
            _logger);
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
        Assert.Equal(_store, write.Store);
        Assert.Empty(_pos.Calls);
    }

    [Fact]
    public async Task A_pos_error_is_parked_for_the_first_retry_time()
    {
        _pos.CreateAnswer = PosAnswer.Answered(500, null, """{"error":"busy"}""", 40);

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.Equal(OrderStatus.RetryScheduled, write.Status);
        Assert.Equal(_now + _options.FirstRetryDelay, write.NextTryAt);
        Assert.Equal("""{"error":"busy"}""", write.ErrorDetail);
        Assert.Equal(500, write.StatusCode);
    }

    [Fact]
    public async Task A_429_waits_for_retry_after()
    {
        _pos.CreateAnswer = PosAnswer.Answered(429, null, null, 40) with { RetryAfter = TimeSpan.FromSeconds(30) };

        await ProcessAsync();

        ResultWrite write = Assert.Single(_repository.Writes);
        Assert.Equal(_now.AddSeconds(30), write.NextTryAt);
        Assert.Null(write.AttemptNumber);
    }

    [Fact]
    public async Task A_429_with_a_date_waits_until_that_date()
    {
        DateTimeOffset later = _now.AddMinutes(2);
        _pos.CreateAnswer = PosAnswer.Answered(429, null, null, 40) with { RetryAt = later };

        await ProcessAsync();

        Assert.Equal(later, Assert.Single(_repository.Writes).NextTryAt);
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
        _repository.NextClaim = new Claim(null, state);

        Settlement settlement = await ProcessAsync();

        Assert.Equal(Settlement.Complete, settlement);
        Assert.Empty(_repository.Writes);
        Assert.Empty(_pos.Calls);
    }

    [Fact]
    public async Task A_held_lease_leaves_the_message_for_its_lock()
    {
        _repository.NextClaim = new Claim(null, ClaimState.LeaseHeld);

        Settlement settlement = await ProcessAsync();

        Assert.Equal(Settlement.LeaveForLock, settlement);
        Assert.Empty(_repository.Writes);
    }

    [Fact]
    public async Task A_write_that_lost_its_lease_still_completes_the_message()
    {
        _repository.WriteSucceeds = false;

        Settlement settlement = await ProcessAsync();

        Assert.Equal(Settlement.Complete, settlement);
        Assert.Equal(1, _logger.Warnings);
    }

    private static Claim Claimed(string rawPayload)
    {
        ClaimedOrder order = new(100245, 1, rawPayload, GrabOrderSamples.StoreId, 2, 0, _now.AddSeconds(45), null);
        return new Claim(order, ClaimState.Claimed);
    }

    private async Task<Settlement> ProcessAsync()
    {
        ProcessingRequest request = new(Grab, OrderId);
        return await _service.ProcessAsync(request, TestContext.Current.CancellationToken);
    }
}
