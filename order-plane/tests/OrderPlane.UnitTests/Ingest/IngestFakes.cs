using OrderPlane.Functions.Adapters.Platforms.Grab;
using OrderPlane.Functions.Core.Ingest;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Ports;

namespace OrderPlane.UnitTests.Ingest;

/// <summary>
/// Only Grab exists, as in Phase 1. The real adapter is used, because it touches no I/O.
/// </summary>
internal sealed class FakePlatformAdapters : IPlatformAdapters
{
    private readonly GrabAdapter _grab = new();

    public IPlatformAdapter? Find(string platform)
    {
        if (platform == GrabAdapter.Code)
        {
            return _grab;
        }

        return null;
    }
}

/// <summary>
/// Runs the work once per call. Rolling back is SQL's job, proved by the integration tests.
/// </summary>
internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int Runs { get; private set; }

    public async Task RunInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        Runs++;
        await work(cancellationToken);
    }
}

/// <summary>
/// Keeps orders in memory and throws the duplicate exceptions SQL's unique keys would cause.
/// </summary>
internal sealed class FakeOrderRepository : IOrderRepository
{
    private readonly Dictionary<string, long> _orderIds = [];

    public Dictionary<long, List<string>> Payloads { get; } = [];

    public Dictionary<long, bool> FirstVersionIsEdit { get; } = [];

    public List<long> Restarted { get; } = [];

    public List<long> Queued { get; } = [];

    /// <summary>
    /// Plays a second call saving the same order a moment before this one's insert.
    /// </summary>
    public bool AnotherCallSavesTheOrderFirst { get; set; }

    public Task<long> AddOrderAsync(string platform, InboundEnvelope envelope, string rawPayload, CancellationToken cancellationToken)
    {
        if (AnotherCallSavesTheOrderFirst)
        {
            AnotherCallSavesTheOrderFirst = false;
            Store(envelope.PlatformOrderId, "the original, saved by another call", isEdit: false);
        }

        if (_orderIds.ContainsKey(envelope.PlatformOrderId))
        {
            throw new OrderAlreadyStoredException(new InvalidOperationException("duplicate key"));
        }

        long orderId = Store(envelope.PlatformOrderId, rawPayload, envelope.IsEdit);
        return Task.FromResult(orderId);
    }

    public Task<long?> RestartForEditAsync(string platform, string platformOrderId, CancellationToken cancellationToken)
    {
        if (!_orderIds.TryGetValue(platformOrderId, out long orderId))
        {
            return Task.FromResult<long?>(null);
        }

        Restarted.Add(orderId);
        return Task.FromResult<long?>(orderId);
    }

    public Task AddEditVersionAsync(long orderId, string rawPayload, CancellationToken cancellationToken)
    {
        List<string> payloads = Payloads[orderId];
        if (payloads.Contains(rawPayload))
        {
            throw new PayloadAlreadyStoredException(new InvalidOperationException("duplicate key"));
        }

        payloads.Add(rawPayload);
        return Task.CompletedTask;
    }

    public Task MarkQueuedAsync(long orderId, CancellationToken cancellationToken)
    {
        Queued.Add(orderId);
        return Task.CompletedTask;
    }

    private long Store(string platformOrderId, string rawPayload, bool isEdit)
    {
        long orderId = _orderIds.Count + 1;
        _orderIds[platformOrderId] = orderId;
        Payloads[orderId] = [rawPayload];
        FirstVersionIsEdit[orderId] = isEdit;
        return orderId;
    }
}

internal sealed class FakeOutboxRepository : IOutboxRepository
{
    public List<(long OrderId, OrderMessage Message)> Rows { get; } = [];

    public List<DateTimeOffset?> ScheduledTimes { get; } = [];

    public List<PendingMessage> Unsent { get; } = [];

    public List<long> Submitted { get; } = [];

    public List<(long Id, string Error)> Failures { get; } = [];

    public bool FailWhenReading { get; set; }

    public bool FailWhenMarking { get; set; }

    public Task AddAsync(long orderId, OrderMessage message, DateTimeOffset? scheduledAt, CancellationToken cancellationToken)
    {
        Rows.Add((orderId, message));
        ScheduledTimes.Add(scheduledAt);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<PendingMessage>> FindUnsentAsync(string platform, string platformOrderId, CancellationToken cancellationToken)
    {
        if (FailWhenReading)
        {
            throw new InvalidOperationException("The database is unreachable.");
        }

        IReadOnlyList<PendingMessage> unsent = [.. Unsent];
        return Task.FromResult(unsent);
    }

    public DateTimeOffset? SweptBefore { get; private set; }

    public Task<IReadOnlyList<PendingMessage>> FindAllUnsentAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken)
    {
        SweptBefore = createdBefore;
        return FindUnsentAsync("", "", cancellationToken);
    }

    public Task MarkSubmittedAsync(long outboxId, CancellationToken cancellationToken)
    {
        if (FailWhenMarking)
        {
            throw new InvalidOperationException("The database is unreachable.");
        }

        Submitted.Add(outboxId);
        return Task.CompletedTask;
    }

    public Task RecordSendFailureAsync(long outboxId, string error, CancellationToken cancellationToken)
    {
        Failures.Add((outboxId, error));
        return Task.CompletedTask;
    }
}

/// <summary>
/// Remembers what was sent, or fails every send when told to.
/// </summary>
internal sealed class FakeOrderQueue : IOrderQueue
{
    public List<PendingMessage> Sent { get; } = [];

    public Exception? FailWith { get; set; }

    public Task SendAsync(PendingMessage message, CancellationToken cancellationToken)
    {
        if (FailWith is not null)
        {
            throw FailWith;
        }

        Sent.Add(message);
        return Task.CompletedTask;
    }
}

internal sealed class FakeOutboxSender : IOutboxSender
{
    public List<string> SentFor { get; } = [];

    public bool AllSent { get; set; } = true;

    public Task<bool> SendUnsentAsync(string platform, string platformOrderId, CancellationToken cancellationToken)
    {
        SentFor.Add($"{platform}:{platformOrderId}");
        return Task.FromResult(AllSent);
    }

    public List<DateTimeOffset> SweptBefore { get; } = [];

    public Task<bool> SendAllUnsentAsync(DateTimeOffset createdBefore, CancellationToken cancellationToken)
    {
        SweptBefore.Add(createdBefore);
        return Task.FromResult(AllSent);
    }
}

/// <summary>
/// Counts sweep requests, or fails to post them.
/// </summary>
internal sealed class FakeSweepRequests : ISweepRequests
{
    public int Requests { get; private set; }

    public bool Fails { get; set; }

    public Task RequestSweepAsync(CancellationToken cancellationToken)
    {
        if (Fails)
        {
            throw new InvalidOperationException("The storage account is unreachable.");
        }

        Requests++;
        return Task.CompletedTask;
    }
}
