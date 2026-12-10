using Microsoft.Extensions.Logging.Abstractions;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.UnitTests.Ingest;
using Xunit;

namespace OrderPlane.UnitTests.Outbox;

/// <summary>
/// Sending after the commit: each row sent then marked, and no failure reaching the reply (ADR-0003 §2).
/// </summary>
public sealed class OutboxSenderTests
{
    private const string Grab = "grab";
    private const string OrderId = "123-CYNKLPCVRN5";

    private readonly FakeOrderRepository _orders = new();
    private readonly FakeOutboxRepository _outbox = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeOrderQueue _queue = new();
    private readonly FakeSweepRequests _sweepRequests = new();
    private readonly OutboxSender _sender;

    public OutboxSenderTests()
    {
        _sender = new OutboxSender(_outbox, _orders, _unitOfWork, _queue, _sweepRequests, NullLogger<OutboxSender>.Instance);
    }

    [Fact]
    public async Task Each_unsent_row_is_sent_then_marked_and_its_order_queued()
    {
        PendingMessage first = Pending(1000);
        PendingMessage second = Pending(1001);
        _outbox.Unsent.AddRange([first, second]);

        await Send();

        Assert.Equal([first, second], _queue.Sent);
        Assert.Equal([1000L, 1001L], _outbox.Submitted);
        Assert.Equal([7L, 7L], _orders.Queued);
    }

    [Fact]
    public async Task A_failed_send_is_recorded_and_stops_the_rest()
    {
        _outbox.Unsent.AddRange([Pending(1000), Pending(1001)]);
        _queue.FailWith = new InvalidOperationException("The messaging entity could not be found.");

        await Send();

        Assert.Empty(_queue.Sent);
        Assert.Equal([(1000L, "The messaging entity could not be found.")], _outbox.Failures);
        Assert.Empty(_outbox.Submitted);
        Assert.Empty(_orders.Queued);
    }

    [Fact]
    public async Task A_failure_while_marking_doesnt_throw()
    {
        _outbox.Unsent.Add(Pending(1000));
        _outbox.FailWhenMarking = true;

        await Send();

        Assert.Single(_queue.Sent);
        Assert.Empty(_orders.Queued);
    }

    [Fact]
    public async Task A_failure_while_reading_doesnt_throw()
    {
        _outbox.FailWhenReading = true;

        await Send();

        Assert.Empty(_queue.Sent);
    }

    [Fact]
    public async Task A_cancelled_request_stops()
    {
        _outbox.Unsent.Add(Pending(1000));
        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();
        _queue.FailWith = new OperationCanceledException(cancelled.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _sender.SendUnsentAsync(Grab, OrderId, cancelled.Token));
    }

    [Fact]
    public async Task Every_row_sent_answers_true()
    {
        _outbox.Unsent.AddRange([Pending(1000), Pending(1001)]);

        bool allSent = await SendAnsweringAsync();

        Assert.True(allSent);
    }

    [Fact]
    public async Task Nothing_to_send_answers_true()
    {
        bool allSent = await SendAnsweringAsync();

        Assert.True(allSent);
    }

    [Fact]
    public async Task A_failed_send_answers_false()
    {
        _outbox.Unsent.Add(Pending(1000));
        _queue.FailWith = new InvalidOperationException("The messaging entity could not be found.");

        bool allSent = await SendAnsweringAsync();

        Assert.False(allSent);
    }

    [Fact]
    public async Task A_failed_mark_answers_false()
    {
        _outbox.Unsent.Add(Pending(1000));
        _outbox.FailWhenMarking = true;

        bool allSent = await SendAnsweringAsync();

        Assert.False(allSent);
    }

    [Fact]
    public async Task A_failed_read_answers_false()
    {
        _outbox.FailWhenReading = true;

        bool allSent = await SendAnsweringAsync();

        Assert.False(allSent);
    }

    /// <summary>
    /// An older row that can't go out holds back the reschedule's message too (M1.12b design).
    /// </summary>
    [Fact]
    public async Task An_older_row_that_fails_answers_false()
    {
        _outbox.Unsent.AddRange([Pending(1000), Pending(1001)]);
        _queue.FailWith = new InvalidOperationException("The messaging entity could not be found.");

        bool allSent = await SendAnsweringAsync();

        Assert.False(allSent);
        Assert.Empty(_outbox.Submitted);
    }

    [Fact]
    public async Task A_failed_send_posts_one_sweep_request()
    {
        _outbox.Unsent.AddRange([Pending(1000), Pending(1001)]);
        _queue.FailWith = new InvalidOperationException("The messaging entity could not be found.");

        await Send();

        Assert.Equal(1, _sweepRequests.Requests);
    }

    [Fact]
    public async Task A_full_send_posts_no_sweep_request()
    {
        _outbox.Unsent.Add(Pending(1000));

        await Send();

        Assert.Equal(0, _sweepRequests.Requests);
    }

    [Fact]
    public async Task A_sweep_request_that_cant_be_posted_doesnt_throw()
    {
        _outbox.Unsent.Add(Pending(1000));
        _queue.FailWith = new InvalidOperationException("The messaging entity could not be found.");
        _sweepRequests.Fails = true;

        bool allSent = await SendAnsweringAsync();

        Assert.False(allSent);
    }

    [Fact]
    public async Task The_sweep_sends_rows_written_before_the_cut_off()
    {
        DateTimeOffset cutOff = DateTimeOffset.UtcNow.AddSeconds(-10);
        PendingMessage row = Pending(1000);
        _outbox.Unsent.Add(row);

        bool allSent = await _sender.SendAllUnsentAsync(cutOff, TestContext.Current.CancellationToken);

        Assert.True(allSent);
        Assert.Equal(cutOff, _outbox.SweptBefore);
        Assert.Equal([row], _queue.Sent);
        Assert.Equal([1000L], _outbox.Submitted);
    }

    /// <summary>
    /// The sweep is the retry: posting a request from it would loop (ADR-0003 §5).
    /// </summary>
    [Fact]
    public async Task A_failed_sweep_answers_false_and_posts_no_request()
    {
        _outbox.Unsent.Add(Pending(1000));
        _queue.FailWith = new InvalidOperationException("The messaging entity could not be found.");

        bool allSent = await _sender.SendAllUnsentAsync(DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);

        Assert.False(allSent);
        Assert.Equal(0, _sweepRequests.Requests);
    }

    [Fact]
    public async Task A_sweep_that_cant_read_the_outbox_answers_false()
    {
        _outbox.FailWhenReading = true;

        bool allSent = await _sender.SendAllUnsentAsync(DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);

        Assert.False(allSent);
    }

    private async Task<bool> SendAnsweringAsync()
    {
        return await _sender.SendUnsentAsync(Grab, OrderId, TestContext.Current.CancellationToken);
    }

    private static PendingMessage Pending(long id)
    {
        return new PendingMessage(id, 7, """{"processingType":"NEW_ORDER"}""", DateTimeOffset.UtcNow, null);
    }

    private async Task Send()
    {
        await _sender.SendUnsentAsync(Grab, OrderId, TestContext.Current.CancellationToken);
    }
}
