using Microsoft.Extensions.Logging;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.Functions.Core.Processing;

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
    }
}
