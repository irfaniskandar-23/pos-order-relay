using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Adapters.Sql.Tables;
using OrderPlane.Functions.Core.Processing;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// The breaker opens once, closes on a success, and a health check moves it only once (ADR-0003 §9, M2 design).
/// </summary>
public sealed class BreakerRepositoryTests(RelayDatabase database)
{
    private const short Threshold = 5;

    private static readonly DateTimeOffset _now = new(2026, 12, 10, 4, 0, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset _healthCheckAt = _now.AddMinutes(1);

    [Fact]
    public async Task The_first_down_creates_the_row_with_a_count_of_one()
    {
        Guid posStoreId = await AddStoreAsync();

        bool opened = await RecordDownAsync(posStoreId);

        Assert.False(opened);
        PosStoreBreaker breaker = await BreakerAsync(posStoreId);
        Assert.False(breaker.IsOpen);
        Assert.Equal((short)1, breaker.ConsecutiveFailureCount);
        Assert.Equal(_now, breaker.CreatedAt);
    }

    [Fact]
    public async Task First_downs_together_create_one_row_and_count_each()
    {
        Guid posStoreId = await AddStoreAsync();

        await Task.WhenAll(RecordDownAsync(posStoreId), RecordDownAsync(posStoreId), RecordDownAsync(posStoreId));

        PosStoreBreaker breaker = await BreakerAsync(posStoreId);
        Assert.Equal((short)3, breaker.ConsecutiveFailureCount);
    }

    [Fact]
    public async Task Downs_below_the_threshold_only_count()
    {
        Guid posStoreId = await AddStoreAsync();

        for (int down = 0; down < Threshold - 1; down++)
        {
            Assert.False(await RecordDownAsync(posStoreId));
        }

        PosStoreBreaker breaker = await BreakerAsync(posStoreId);
        Assert.False(breaker.IsOpen);
        Assert.Equal((short)4, breaker.ConsecutiveFailureCount);
        Assert.Null(breaker.OpenedAt);
    }

    [Fact]
    public async Task The_down_that_reaches_the_threshold_opens_it_once()
    {
        Guid posStoreId = await AddStoreAsync();
        for (int down = 0; down < Threshold - 1; down++)
        {
            await RecordDownAsync(posStoreId);
        }

        bool opened = await RecordDownAsync(posStoreId);
        bool openedAgain = await RecordDownAsync(posStoreId);

        Assert.True(opened);
        Assert.False(openedAgain);
        PosStoreBreaker breaker = await BreakerAsync(posStoreId);
        Assert.True(breaker.IsOpen);
        Assert.Equal(_now, breaker.OpenedAt);
        Assert.Equal(_healthCheckAt, breaker.NextHealthCheckAt);
        Assert.Equal(_now, breaker.UpdatedAt);
    }

    [Fact]
    public async Task Two_runs_reaching_the_threshold_together_open_it_once()
    {
        Guid posStoreId = await AddStoreAsync();
        for (int down = 0; down < Threshold - 2; down++)
        {
            await RecordDownAsync(posStoreId);
        }

        bool[] opened = await Task.WhenAll(RecordDownAsync(posStoreId), RecordDownAsync(posStoreId), RecordDownAsync(posStoreId));

        Assert.Single(opened, wasOpened => wasOpened);
    }

    [Fact]
    public async Task A_success_resets_the_count_and_closes_it()
    {
        Guid posStoreId = await OpenStoreAsync();

        await using (RelayDbContext context = database.CreateContext())
        {
            await new BreakerRepository(context).RecordUpAsync(posStoreId, _now, Ct);
        }

        PosStoreBreaker breaker = await BreakerAsync(posStoreId);
        Assert.False(breaker.IsOpen);
        Assert.Equal((short)0, breaker.ConsecutiveFailureCount);
        Assert.Null(breaker.OpenedAt);
        Assert.Null(breaker.NextHealthCheckAt);
    }

    [Fact]
    public async Task Find_reads_the_open_breaker()
    {
        Guid posStoreId = await OpenStoreAsync();

        await using RelayDbContext context = database.CreateContext();
        BreakerState? state = await new BreakerRepository(context).FindAsync(posStoreId, Ct);

        Assert.Equal(new BreakerState(true, _now, _healthCheckAt), state);
    }

    [Fact]
    public async Task A_store_before_its_first_down_has_no_row_and_a_success_adds_none()
    {
        Guid posStoreId = await AddStoreAsync();
        await using RelayDbContext context = database.CreateContext();
        BreakerRepository repository = new(context);

        await repository.RecordUpAsync(posStoreId, _now, Ct);
        BreakerState? state = await repository.FindAsync(posStoreId, Ct);

        Assert.Null(state);
    }

    [Fact]
    public async Task A_health_check_closes_only_what_it_saw()
    {
        Guid posStoreId = await OpenStoreAsync();
        await using RelayDbContext context = database.CreateContext();
        BreakerRepository repository = new(context);

        bool stale = await repository.CloseAsync(posStoreId, _healthCheckAt.AddSeconds(1), _now, Ct);
        bool closed = await repository.CloseAsync(posStoreId, _healthCheckAt, _now, Ct);

        Assert.False(stale);
        Assert.True(closed);
    }

    [Fact]
    public async Task A_redelivered_health_check_reschedules_once()
    {
        Guid posStoreId = await OpenStoreAsync();
        DateTimeOffset next = _healthCheckAt.AddMinutes(2);
        await using RelayDbContext context = database.CreateContext();
        BreakerRepository repository = new(context);

        bool first = await repository.RescheduleHealthCheckAsync(posStoreId, _healthCheckAt, next, _now, Ct);
        bool second = await repository.RescheduleHealthCheckAsync(posStoreId, _healthCheckAt, next.AddMinutes(1), _now, Ct);

        Assert.True(first);
        Assert.False(second);
        Assert.Equal(next, (await BreakerAsync(posStoreId)).NextHealthCheckAt);
    }

    private async Task<bool> RecordDownAsync(Guid posStoreId)
    {
        await using RelayDbContext context = database.CreateContext();
        return await new BreakerRepository(context).RecordDownAsync(posStoreId, Threshold, _now, _healthCheckAt, Ct);
    }

    private async Task<Guid> OpenStoreAsync()
    {
        Guid posStoreId = await AddStoreAsync();
        for (int down = 0; down < Threshold; down++)
        {
            await RecordDownAsync(posStoreId);
        }

        return posStoreId;
    }

    /// <summary>
    /// A POS store with no breaker row, like every store until its first "POS down".
    /// </summary>
    private async Task<Guid> AddStoreAsync()
    {
        int posCustomerId = Random.Shared.Next(100_000, int.MaxValue);
        var posStoreId = Guid.NewGuid();

        await using RelayDbContext context = database.CreateContext();
        context.PosCustomers.Add(new PosCustomer { PosCustomerId = posCustomerId, Name = "Test customer" });
        context.PosStores.Add(new PosStore { PosStoreId = posStoreId, PosCustomerId = posCustomerId, Name = "Test store" });
        await context.SaveChangesAsync(Ct);

        return posStoreId;
    }

    private async Task<PosStoreBreaker> BreakerAsync(Guid posStoreId)
    {
        await using RelayDbContext context = database.CreateContext();
        return await context.PosStoreBreakers
            .AsNoTracking()
            .SingleAsync(breaker => breaker.PosStoreId == posStoreId, Ct);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
