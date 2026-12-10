using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Adapters.Sql.Tables;
using OrderPlane.Functions.Core.Ingest;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// The SQL after a send: unsent rows, "submitted" and "queued" as guarded updates (ADR-0003 §2, data model).
/// </summary>
public sealed class OutboxSendRepositoryTests(RelayDatabase database)
{
    private const string Grab = "grab";

    private const string TraceParent = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";

    [Fact]
    public async Task Unsent_rows_come_oldest_first_and_skip_submitted_ones()
    {
        (long orderId, string platformOrderId) = await AddOrderAsync();
        long first = await AddMessageAsync(orderId, ProcessingType.NewOrder);
        long second = await AddMessageAsync(orderId, ProcessingType.Edit);
        long third = await AddMessageAsync(orderId, ProcessingType.Edit);
        await RunAsync(context => new OutboxRepository(context).MarkSubmittedAsync(second, Ct));

        IReadOnlyList<PendingMessage> unsent = await FindUnsentAsync(platformOrderId);

        Assert.Equal([first, third], unsent.Select(message => message.Id));
        Assert.All(unsent, message => Assert.Equal(orderId, message.OrderId));
    }

    [Fact]
    public async Task A_scheduled_row_keeps_its_time_and_type()
    {
        (long orderId, _) = await AddOrderAsync();
        DateTimeOffset scheduledAt = new(2026, 12, 9, 7, 0, 46, TimeSpan.Zero);
        OrderMessage message = new(Grab, "any", "GF-123", ProcessingType.Edit);

        await RunAsync(context => new OutboxRepository(context).AddAsync(orderId, message, scheduledAt, Ct));

        await using RelayDbContext context = database.CreateContext();
        OutboxMessage row = await context.OutboxMessages.SingleAsync(row => row.OrderId == orderId, Ct);
        Assert.Equal(scheduledAt, row.ScheduledAt);
        Assert.Equal(ProcessingType.Edit, row.ProcessingType);
        Assert.Contains("\"processingType\":\"EDIT\"", row.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rows_of_other_orders_are_not_unsent_rows_of_this_one()
    {
        (long otherOrderId, _) = await AddOrderAsync();
        await AddMessageAsync(otherOrderId, ProcessingType.NewOrder);
        (_, string platformOrderId) = await AddOrderAsync();

        IReadOnlyList<PendingMessage> unsent = await FindUnsentAsync(platformOrderId);

        Assert.Empty(unsent);
    }

    [Fact]
    public async Task Submitted_changes_only_an_unsent_row()
    {
        (long orderId, _) = await AddOrderAsync();
        long outboxId = await AddMessageAsync(orderId, ProcessingType.NewOrder);

        await RunAsync(context => new OutboxRepository(context).MarkSubmittedAsync(outboxId, Ct));
        DateTimeOffset? firstTime = await SubmittedAtAsync(outboxId);
        await RunAsync(context => new OutboxRepository(context).MarkSubmittedAsync(outboxId, Ct));

        Assert.NotNull(firstTime);
        Assert.Equal(firstTime, await SubmittedAtAsync(outboxId));
    }

    [Fact]
    public async Task Queued_moves_a_received_order_and_its_status_time()
    {
        (long orderId, _) = await AddOrderAsync();
        Order before = await OrderAsync(orderId);

        await RunAsync(context => new OrderRepository(context).MarkQueuedAsync(orderId, Ct));

        Order after = await OrderAsync(orderId);
        Assert.Equal(OrderStatus.Queued, after.Status);
        Assert.True(after.StatusChangedAt >= before.StatusChangedAt);
        Assert.Equal(TimeSpan.Zero, after.StatusChangedAt.Offset);
    }

    [Fact]
    public async Task Queued_leaves_an_order_that_has_moved_on()
    {
        (long orderId, _) = await AddOrderAsync();
        await ScheduleRetryAsync(orderId);

        await RunAsync(context => new OrderRepository(context).MarkQueuedAsync(orderId, Ct));

        Assert.Equal(OrderStatus.RetryScheduled, (await OrderAsync(orderId)).Status);
    }

    [Fact]
    public async Task A_send_failure_counts_up_and_cuts_the_error()
    {
        (long orderId, _) = await AddOrderAsync();
        long outboxId = await AddMessageAsync(orderId, ProcessingType.NewOrder);
        string longError = new('x', 1200);

        await RunAsync(context => new OutboxRepository(context).RecordSendFailureAsync(outboxId, "first", Ct));
        await RunAsync(context => new OutboxRepository(context).RecordSendFailureAsync(outboxId, longError, Ct));

        await using RelayDbContext check = database.CreateContext();
        OutboxMessage row = await check.OutboxMessages.SingleAsync(message => message.Id == outboxId, Ct);
        Assert.Equal(2, row.SendFailureCount);
        Assert.Equal(1000, row.LastSendError!.Length);
        Assert.Null(row.SubmittedAt);
    }

    /// <summary>
    /// A second sender's failure after the first one succeeded must not blame a sent row (data model: OutboxMessages).
    /// </summary>
    [Fact]
    public async Task A_send_failure_leaves_a_submitted_row_alone()
    {
        (long orderId, _) = await AddOrderAsync();
        long outboxId = await AddMessageAsync(orderId, ProcessingType.NewOrder);

        await RunAsync(context => new OutboxRepository(context).MarkSubmittedAsync(outboxId, Ct));
        await RunAsync(context => new OutboxRepository(context).RecordSendFailureAsync(outboxId, "late failure", Ct));

        await using RelayDbContext check = database.CreateContext();
        OutboxMessage row = await check.OutboxMessages.SingleAsync(message => message.Id == outboxId, Ct);
        Assert.Equal(0, row.SendFailureCount);
        Assert.Null(row.LastSendError);
    }

    /// <summary>
    /// The sweep reads every order's unsent rows; other tests' rows may be there too.
    /// </summary>
    [Fact]
    public async Task The_sweep_finds_unsent_rows_of_every_order()
    {
        (long firstOrder, _) = await AddOrderAsync();
        (long secondOrder, _) = await AddOrderAsync();
        long first = await AddMessageAsync(firstOrder, ProcessingType.NewOrder);
        long second = await AddMessageAsync(secondOrder, ProcessingType.NewOrder);
        long submitted = await AddMessageAsync(firstOrder, ProcessingType.Edit);
        await RunAsync(context => new OutboxRepository(context).MarkSubmittedAsync(submitted, Ct));

        IReadOnlyList<PendingMessage> unsent = await FindAllUnsentAsync(DateTimeOffset.UtcNow.AddMinutes(1));

        var ids = unsent
            .Select(message => message.Id)
            .ToList();
        Assert.Contains(first, ids);
        Assert.Contains(second, ids);
        Assert.DoesNotContain(submitted, ids);
        Assert.Equal(ids.Order(), ids);
    }

    [Fact]
    public async Task The_sweep_leaves_a_row_written_after_the_cut_off()
    {
        (long orderId, _) = await AddOrderAsync();
        long outboxId = await AddMessageAsync(orderId, ProcessingType.NewOrder);
        DateTimeOffset createdAt = await CreatedAtAsync(outboxId);

        IReadOnlyList<PendingMessage> unsent = await FindAllUnsentAsync(createdAt);

        Assert.DoesNotContain(unsent, message => message.Id == outboxId);
    }

    [Fact]
    public async Task An_unsent_row_carries_its_trace_parent()
    {
        (long orderId, _) = await AddOrderAsync();
        long outboxId = await AddMessageAsync(orderId, ProcessingType.NewOrder);
        await RunAsync(context => SetTraceParentAsync(context, outboxId));

        IReadOnlyList<PendingMessage> unsent = await FindAllUnsentAsync(DateTimeOffset.UtcNow.AddMinutes(1));

        PendingMessage row = Assert.Single(unsent, message => message.Id == outboxId);
        Assert.Equal(TraceParent, row.TraceParent);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(long OrderId, string PlatformOrderId)> AddOrderAsync()
    {
        string platformOrderId = Guid.NewGuid().ToString("N");
        InboundEnvelope envelope = new(platformOrderId, "1-CYNGRUNGSBCCC", "GF-123", false);

        await using RelayDbContext context = database.CreateContext();
        long orderId = await new OrderRepository(context).AddOrderAsync(Grab, envelope, """{"orderID":"x"}""", Ct);
        return (orderId, platformOrderId);
    }

    private async Task<long> AddMessageAsync(long orderId, ProcessingType processingType)
    {
        OrderMessage message = new(Grab, "any", null, processingType);

        await using RelayDbContext context = database.CreateContext();
        await new OutboxRepository(context).AddAsync(orderId, message, null, Ct);
        return await context.OutboxMessages
            .Where(row => row.OrderId == orderId)
            .MaxAsync(row => row.Id, Ct);
    }

    private async Task<IReadOnlyList<PendingMessage>> FindUnsentAsync(string platformOrderId)
    {
        await using RelayDbContext context = database.CreateContext();
        return await new OutboxRepository(context).FindUnsentAsync(Grab, platformOrderId, Ct);
    }

    private async Task<IReadOnlyList<PendingMessage>> FindAllUnsentAsync(DateTimeOffset createdBefore)
    {
        await using RelayDbContext context = database.CreateContext();
        return await new OutboxRepository(context).FindAllUnsentAsync(createdBefore, Ct);
    }

    private async Task<DateTimeOffset> CreatedAtAsync(long outboxId)
    {
        await using RelayDbContext context = database.CreateContext();
        return await context.OutboxMessages
            .Where(row => row.Id == outboxId)
            .Select(row => row.CreatedAt)
            .SingleAsync(Ct);
    }

    private static async Task SetTraceParentAsync(RelayDbContext context, long outboxId)
    {
        await context.OutboxMessages
            .Where(row => row.Id == outboxId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.TraceParent, TraceParent), Ct);
    }

    private async Task RunAsync(Func<RelayDbContext, Task> step)
    {
        await using RelayDbContext context = database.CreateContext();
        await step(context);
    }

    private async Task<DateTimeOffset?> SubmittedAtAsync(long outboxId)
    {
        await using RelayDbContext context = database.CreateContext();
        return await context.OutboxMessages
            .Where(row => row.Id == outboxId)
            .Select(row => row.SubmittedAt)
            .SingleAsync(Ct);
    }

    private async Task<Order> OrderAsync(long orderId)
    {
        await using RelayDbContext context = database.CreateContext();
        return await context.Orders
            .AsNoTracking()
            .SingleAsync(row => row.Id == orderId, Ct);
    }

    private async Task ScheduleRetryAsync(long orderId)
    {
        await using RelayDbContext context = database.CreateContext();
        await context.Database.ExecuteSqlAsync($"""
            UPDATE dbo.Orders
            SET Status = 'RETRY_SCHEDULED', ReasonCode = 'TIMEOUT', AttemptCount = 1,
                NextTryAt = DATEADD(MINUTE, 5, TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00'))
            WHERE Id = {orderId}
            """, Ct);
    }
}
