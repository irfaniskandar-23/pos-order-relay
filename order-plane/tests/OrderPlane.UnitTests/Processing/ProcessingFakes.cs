using Microsoft.Extensions.Logging;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Core.Recovery;

namespace OrderPlane.UnitTests.Processing;

/// <summary>
/// Hands out the claim it's given and keeps every result write, so tests read what the service decided.
/// </summary>
internal sealed class FakeProcessingRepository : IProcessingRepository
{
    public Claim NextClaim { get; set; } = new(null, ClaimState.NotFound, null);

    public PosStoreRef? Store { get; set; }

    public bool WriteSucceeds { get; set; } = true;

    public List<ResultWrite> Writes { get; } = [];

    public HealthCheckTarget? HealthCheckTarget { get; set; }

    public Task<Claim> ClaimAsync(ProcessingRequest request, DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken cancellationToken)
    {
        return Task.FromResult(NextClaim);
    }

    public Task<PosStoreRef?> FindStoreAsync(string platform, string platformStoreId, CancellationToken cancellationToken)
    {
        return Task.FromResult(Store);
    }

    public Task<bool> WriteResultAsync(ResultWrite write, DateTimeOffset now, CancellationToken cancellationToken)
    {
        Writes.Add(write);
        return Task.FromResult(WriteSucceeds);
    }

    public Task<HealthCheckTarget?> FindHealthCheckTargetAsync(string platform, string platformOrderId, CancellationToken cancellationToken)
    {
        return Task.FromResult(HealthCheckTarget);
    }
}

internal sealed class FakePos : IPos
{
    public PosAnswer CreateAnswer { get; set; } = PosAnswer.Answered(201, 123456, null, 40);

    public PosAnswer FindAnswer { get; set; } = PosAnswer.Answered(200, 123456, null, 20);

    public PosAnswer UpdateAnswer { get; set; } = PosAnswer.Answered(200, 123456, null, 50);

    public List<string> Calls { get; } = [];

    public string? CreateKey { get; private set; }

    public string? UpdateKey { get; private set; }

    public int? UpdatedPosOrderId { get; private set; }

    public Task<PosAnswer> CreateAsync(StandardOrder order, Guid posStoreId, string posKey, string idempotencyKey, CancellationToken cancellationToken)
    {
        Calls.Add("create");
        CreateKey = idempotencyKey;
        return Task.FromResult(CreateAnswer);
    }

    public Task<PosAnswer> FindAsync(string externalOrderId, string posKey, CancellationToken cancellationToken)
    {
        Calls.Add("find");
        return Task.FromResult(FindAnswer);
    }

    public Task<PosAnswer> UpdateAsync(StandardOrder order, Guid posStoreId, int posOrderId, string posKey, string idempotencyKey, CancellationToken cancellationToken)
    {
        Calls.Add("update");
        UpdateKey = idempotencyKey;
        UpdatedPosOrderId = posOrderId;
        return Task.FromResult(UpdateAnswer);
    }
}

internal sealed class FakePosKeys : IPosKeys
{
    public string? Key { get; set; } = "local-key";

    public string? Find(int posCustomerId)
    {
        return Key;
    }
}

internal sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow()
    {
        return now;
    }
}

/// <summary>
/// Counts warnings, because a lost lease must be visible in the logs.
/// </summary>
internal sealed class CountingLogger<T> : ILogger<T>
{
    public int Warnings { get; private set; }

    public List<string> Information { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return null;
    }

    public bool IsEnabled(LogLevel logLevel)
    {
        return true;
    }

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (logLevel == LogLevel.Warning)
        {
            Warnings++;
        }

        if (logLevel == LogLevel.Information)
        {
            string message = formatter(state, exception);
            Information.Add(message);
        }
    }
}

/// <summary>
/// One store's breaker, recording each call so tests read what the run did to it.
/// </summary>
internal sealed class FakeBreakerRepository : IBreakerRepository
{
    public BreakerState? State { get; set; } = new(false, null, null);

    public bool OpensOnDown { get; set; }

    public bool Moves { get; set; } = true;

    public List<string> Calls { get; } = [];

    public DateTimeOffset? RecordedHealthCheckAt { get; private set; }

    public Task<BreakerState?> FindAsync(Guid posStoreId, CancellationToken cancellationToken)
    {
        return Task.FromResult(State);
    }

    public Task<bool> RecordDownAsync(Guid posStoreId, short threshold, DateTimeOffset now, DateTimeOffset nextHealthCheckAt, CancellationToken cancellationToken)
    {
        Calls.Add("down");
        RecordedHealthCheckAt = nextHealthCheckAt;
        return Task.FromResult(OpensOnDown);
    }

    public Task RecordUpAsync(Guid posStoreId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        Calls.Add("up");
        return Task.CompletedTask;
    }

    public Task<bool> CloseAsync(Guid posStoreId, DateTimeOffset seenNextHealthCheckAt, DateTimeOffset now, CancellationToken cancellationToken)
    {
        Calls.Add("close");
        return Task.FromResult(Moves);
    }

    public Task<bool> RescheduleHealthCheckAsync(Guid posStoreId, DateTimeOffset seenNextHealthCheckAt, DateTimeOffset next, DateTimeOffset now, CancellationToken cancellationToken)
    {
        Calls.Add("reschedule");
        RecordedHealthCheckAt = next;
        return Task.FromResult(Moves);
    }
}

/// <summary>
/// Releases the orders it's given, recording which store asked.
/// </summary>
internal sealed class FakeRecoveryRepository : IRecoveryRepository
{
    public List<ReleasedOrder> Parked { get; } = [];

    public List<Guid> ReleasedFor { get; } = [];

    public Task<IReadOnlyList<ReleasedOrder>> ReleaseParkedAsync(Guid posStoreId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ReleasedFor.Add(posStoreId);
        IReadOnlyList<ReleasedOrder> released = [.. Parked];
        return Task.FromResult(released);
    }

    public int StuckCount { get; set; }

    public List<StoreFailureRate> Rates { get; } = [];

    public (DateTimeOffset From, DateTimeOffset To)? RateWindow { get; private set; }

    public Task<IReadOnlyList<ReleasedOrder>> ReleaseOnePerStoreAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        IReadOnlyList<ReleasedOrder> released = [.. Parked];
        return Task.FromResult(released);
    }

    public Task<int> CountStuckAsync(DateTimeOffset now, TimeSpan queuedMargin, TimeSpan retryMargin, CancellationToken cancellationToken)
    {
        return Task.FromResult(StuckCount);
    }

    public Task<IReadOnlyList<StoreFailureRate>> FailureRatesAsync(DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, TimeSpan queuedMargin, TimeSpan retryMargin, CancellationToken cancellationToken)
    {
        RateWindow = (from, to);
        IReadOnlyList<StoreFailureRate> rates = [.. Rates];
        return Task.FromResult(rates);
    }
}

/// <summary>
/// Keeps every alert raised.
/// </summary>
internal sealed class FakeAlerts : IAlerts
{
    public List<DailyCheckFindings> Raised { get; } = [];

    public Task RaiseDailyCheckAsync(DailyCheckFindings findings, CancellationToken cancellationToken)
    {
        Raised.Add(findings);
        return Task.CompletedTask;
    }
}
