using Microsoft.Extensions.Logging.Abstractions;
using OrderPlane.Functions.Core.Admin;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.UnitTests.Ingest;
using OrderPlane.UnitTests.Processing;
using Xunit;

namespace OrderPlane.UnitTests.Admin;

/// <summary>
/// A re-run queues FAILED and REJECTED orders through the outbox, and says why it skipped the rest (ADR-0014 §4).
/// </summary>
public sealed class RerunServiceTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 17, 4, 0, 0, TimeSpan.Zero);

    private readonly FakeRerunRepository _repository = new();

    private readonly FakeUnitOfWork _unitOfWork = new();

    private readonly FakeOutboxRepository _outbox = new();

    private readonly FakeOutboxSender _sender = new();

    private readonly RerunService _service;

    public RerunServiceTests()
    {
        _service = new RerunService(_repository, _unitOfWork, _outbox, _sender, new FixedTime(_now), NullLogger<RerunService>.Instance);
    }

    [Fact]
    public async Task A_failed_order_is_queued_with_its_new_rerun_number_and_a_rerun_message()
    {
        RerunTarget order = new("grab", "100-FAILED");
        _repository.Rerunnable[order] = new RerunOrder(7, 2, "GF-7");

        IReadOnlyList<RerunResult> results = await _service.RerunAsync([order], CancellationToken.None);

        RerunResult result = Assert.Single(results);
        Assert.True(result.IsQueued);
        Assert.Equal((short)2, result.RerunNumber);
        (long orderId, OrderMessage message) = Assert.Single(_outbox.Rows);
        Assert.Equal(7, orderId);
        Assert.Equal(ProcessingType.Rerun, message.ProcessingType);
        Assert.Equal(["grab:100-FAILED"], _sender.SentFor);
    }

    [Fact]
    public async Task An_order_in_another_status_is_skipped_with_its_status()
    {
        RerunTarget order = new("grab", "200-DONE");
        _repository.Statuses[order] = "COMPLETED";

        IReadOnlyList<RerunResult> results = await _service.RerunAsync([order], CancellationToken.None);

        RerunResult result = Assert.Single(results);
        Assert.False(result.IsQueued);
        Assert.Equal("The order is COMPLETED, not FAILED or REJECTED.", result.Reason);
        Assert.Empty(_outbox.Rows);
        Assert.Empty(_sender.SentFor);
    }

    [Fact]
    public async Task An_order_waiting_for_setup_is_skipped()
    {
        RerunTarget order = new("grab", "300-SETUP");
        _repository.Statuses[order] = "REQUIRE_SETUP";

        IReadOnlyList<RerunResult> results = await _service.RerunAsync([order], CancellationToken.None);

        Assert.Equal("The order is REQUIRE_SETUP, not FAILED or REJECTED.", Assert.Single(results).Reason);
    }

    [Fact]
    public async Task An_unknown_order_is_skipped_as_not_found()
    {
        IReadOnlyList<RerunResult> results = await _service.RerunAsync([new RerunTarget("grab", "404")], CancellationToken.None);

        Assert.Equal("No order has this ID.", Assert.Single(results).Reason);
    }

    [Fact]
    public async Task The_same_order_twice_is_rerun_once()
    {
        RerunTarget order = new("grab", "100-FAILED");
        _repository.Rerunnable[order] = new RerunOrder(7, 1, null);

        IReadOnlyList<RerunResult> results = await _service.RerunAsync([order, new RerunTarget("grab", "100-FAILED")], CancellationToken.None);

        Assert.Single(results);
        Assert.Equal(1, _unitOfWork.Runs);
    }

    [Fact]
    public async Task Each_order_has_its_own_transaction_and_keeps_the_order_asked()
    {
        RerunTarget first = new("grab", "1");
        RerunTarget second = new("grab", "2");
        _repository.Rerunnable[second] = new RerunOrder(2, 1, null);
        _repository.Statuses[first] = "QUEUED";

        IReadOnlyList<RerunResult> results = await _service.RerunAsync([first, second], CancellationToken.None);

        Assert.Equal(2, _unitOfWork.Runs);
        Assert.Equal([first, second], results.Select(result => result.Order));
    }
}

/// <summary>
/// Plays the guarded update: an order queues once, then reads as QUEUED.
/// </summary>
internal sealed class FakeRerunRepository : IRerunRepository
{
    public Dictionary<RerunTarget, RerunOrder> Rerunnable { get; } = [];

    public Dictionary<RerunTarget, string> Statuses { get; } = [];

    public Task<RerunOrder?> QueueForRerunAsync(RerunTarget target, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!Rerunnable.Remove(target, out RerunOrder? order))
        {
            return Task.FromResult<RerunOrder?>(null);
        }

        Statuses[target] = "QUEUED";
        return Task.FromResult<RerunOrder?>(order);
    }

    public Task<string?> FindStatusAsync(RerunTarget target, CancellationToken cancellationToken)
    {
        Statuses.TryGetValue(target, out string? status);
        return Task.FromResult(status);
    }
}
