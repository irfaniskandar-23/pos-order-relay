using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Recovery;
using OrderPlane.UnitTests.Ingest;
using OrderPlane.UnitTests.Processing;
using Xunit;

namespace OrderPlane.UnitTests.Recovery;

/// <summary>
/// The sweep throws when a row is left, so the queue trigger retries it (ADR-0003 §5, M2 design).
/// </summary>
public sealed class SweepServiceTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 10, 5, 0, 0, TimeSpan.Zero);

    private readonly FakeOutboxSender _sender = new();

    private readonly SweepService _service;

    public SweepServiceTests()
    {
        _service = new SweepService(_sender, Options.Create(new SweepOptions()), new FixedTime(_now), NullLogger<SweepService>.Instance);
    }

    [Fact]
    public async Task A_full_sweep_leaves_young_rows_to_their_writers()
    {
        await _service.SweepAsync(TestContext.Current.CancellationToken);

        Assert.Equal([_now.AddSeconds(-10)], _sender.SweptBefore);
    }

    [Fact]
    public async Task A_row_left_unsent_throws()
    {
        _sender.AllSent = false;

        await Assert.ThrowsAsync<SweepFailedException>(() => _service.SweepAsync(TestContext.Current.CancellationToken));
    }
}
