using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Adapters.Sql.Tables;
using OrderPlane.Functions.Core.Ingest;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// The webhook's SQL against a real SQL Server: unique keys, the edit's reset, and the rollback (ADR-0003 §3, data model).
/// </summary>
public sealed class IngestRepositoryTests(RelayDatabase database)
{
    private const string Grab = "grab";
    private const string StoreId = "1-CYNGRUNGSBCCC";
    private const string Payload = """{"orderID":"x","note":"少糖"}""";

    [Fact]
    public async Task A_new_order_is_received_with_its_first_version()
    {
        InboundEnvelope envelope = NewEnvelope(isEdit: false);

        long orderId = await AddOrderAsync(envelope, Payload);

        await using RelayDbContext context = database.CreateContext();
        Order order = await context.Orders.SingleAsync(row => row.Id == orderId, Ct);
        Assert.Equal(OrderStatus.Received, order.Status);
        Assert.Equal(StoreId, order.PlatformStoreId);
        Assert.Equal("GF-123", order.PlatformShortOrderNumber);
        Assert.Equal(0, order.AttemptCount);
        Assert.Equal(TimeSpan.Zero, order.CreatedAt.Offset);

        OrderVersion version = await context.OrderVersions.SingleAsync(row => row.OrderId == orderId, Ct);
        Assert.Equal(1, version.Version);
        Assert.False(version.IsEdit);
        Assert.Equal(Payload, version.RawPayload);
    }

    [Fact]
    public async Task An_edit_saved_first_is_version_1_marked_as_an_edit()
    {
        long orderId = await AddOrderAsync(NewEnvelope(isEdit: true), Payload);

        await using RelayDbContext context = database.CreateContext();
        OrderVersion version = await context.OrderVersions.SingleAsync(row => row.OrderId == orderId, Ct);
        Assert.Equal(1, version.Version);
        Assert.True(version.IsEdit);
    }

    [Fact]
    public async Task The_same_order_twice_is_already_stored()
    {
        InboundEnvelope envelope = NewEnvelope(isEdit: false);
        await AddOrderAsync(envelope, Payload);

        await Assert.ThrowsAsync<OrderAlreadyStoredException>(() => AddOrderAsync(envelope, "{}"));

        await using RelayDbContext context = database.CreateContext();
        int orders = await context.Orders.CountAsync(row => row.PlatformOrderId == envelope.PlatformOrderId, Ct);
        Assert.Equal(1, orders);
    }

    [Fact]
    public async Task An_edit_restarts_an_order_waiting_for_a_retry()
    {
        InboundEnvelope envelope = NewEnvelope(isEdit: false);
        long orderId = await AddOrderAsync(envelope, Payload);
        await ScheduleRetryAsync(orderId);
        DateTimeOffset scheduledAt = await StatusChangedAtAsync(orderId);

        long? restarted = await RunAsync(work => work.Orders.RestartForEditAsync(Grab, envelope.PlatformOrderId, Ct));

        Assert.Equal(orderId, restarted);
        await using RelayDbContext context = database.CreateContext();
        Order order = await context.Orders.SingleAsync(row => row.Id == orderId, Ct);
        Assert.Equal(OrderStatus.Received, order.Status);
        Assert.Null(order.ReasonCode);
        Assert.Null(order.NextTryAt);
        Assert.Equal(0, order.AttemptCount);
        Assert.True(order.StatusChangedAt > scheduledAt);
    }

    [Fact]
    public async Task An_edit_of_a_received_order_keeps_its_status_time()
    {
        InboundEnvelope envelope = NewEnvelope(isEdit: false);
        long orderId = await AddOrderAsync(envelope, Payload);
        DateTimeOffset receivedAt = await StatusChangedAtAsync(orderId);

        await RunAsync(work => work.Orders.RestartForEditAsync(Grab, envelope.PlatformOrderId, Ct));

        Assert.Equal(receivedAt, await StatusChangedAtAsync(orderId));
    }

    [Fact]
    public async Task A_restart_finds_no_order_that_isnt_stored()
    {
        long? restarted = await RunAsync(work => work.Orders.RestartForEditAsync(Grab, Guid.NewGuid().ToString("N"), Ct));

        Assert.Null(restarted);
    }

    [Fact]
    public async Task Edits_are_numbered_after_the_versions_stored()
    {
        long orderId = await AddOrderAsync(NewEnvelope(isEdit: false), Payload);

        await RunAsync(work => AddEditAsync(work, orderId, """{"edit":1}"""));
        await RunAsync(work => AddEditAsync(work, orderId, """{"edit":2}"""));

        await using RelayDbContext context = database.CreateContext();
        List<OrderVersion> versions = await context.OrderVersions
            .Where(row => row.OrderId == orderId)
            .OrderBy(row => row.Version)
            .ToListAsync(Ct);
        Assert.Equal([1, 2, 3], versions.Select(row => (int)row.Version));
        Assert.Equal([false, true, true], versions.Select(row => row.IsEdit));
    }

    [Fact]
    public async Task A_repeated_edit_rolls_back_the_whole_edit()
    {
        InboundEnvelope envelope = NewEnvelope(isEdit: false);
        long orderId = await AddOrderAsync(envelope, Payload);
        await RunAsync(work => AddEditAsync(work, orderId, """{"edit":1}"""));
        await ScheduleRetryAsync(orderId);

        await Assert.ThrowsAsync<PayloadAlreadyStoredException>(() => RunAsync(work => RestartAndAddEditAsync(work, envelope, """{"edit":1}""")));

        await using RelayDbContext context = database.CreateContext();
        Order order = await context.Orders.SingleAsync(row => row.Id == orderId, Ct);
        Assert.Equal(OrderStatus.RetryScheduled, order.Status);
        Assert.Equal(3, order.AttemptCount);
    }

    [Fact]
    public async Task An_outbox_row_carries_the_message_and_waits_to_be_sent()
    {
        InboundEnvelope envelope = NewEnvelope(isEdit: false);
        long orderId = await AddOrderAsync(envelope, Payload);
        OrderMessage message = new(Grab, envelope.PlatformOrderId, "GF-123", ProcessingType.NewOrder);

        await RunAsync(work => AddMessageAsync(work, orderId, message));

        await using RelayDbContext context = database.CreateContext();
        OutboxMessage row = await context.OutboxMessages.SingleAsync(outbox => outbox.OrderId == orderId, Ct);
        Assert.Equal(ProcessingType.NewOrder, row.ProcessingType);
        Assert.Null(row.SubmittedAt);
        Assert.Equal(0, row.SendFailureCount);

        using var body = JsonDocument.Parse(row.Body);
        Assert.Equal(Grab, body.RootElement.GetProperty("platform").GetString());
        Assert.Equal(envelope.PlatformOrderId, body.RootElement.GetProperty("platformOrderId").GetString());
        Assert.Equal("GF-123", body.RootElement.GetProperty("platformShortOrderNumber").GetString());
        Assert.Equal("NEW_ORDER", body.RootElement.GetProperty("processingType").GetString());
    }

    [Fact]
    public async Task An_outbox_row_carries_the_current_trace()
    {
        long orderId = await AddOrderAsync(NewEnvelope(isEdit: false), Payload);
        OrderMessage message = new(Grab, "any", null, ProcessingType.NewOrder);

        using Activity activity = new("webhook");
        activity.SetIdFormat(ActivityIdFormat.W3C);
        activity.Start();
        await RunAsync(work => AddMessageAsync(work, orderId, message));
        activity.Stop();

        await using RelayDbContext context = database.CreateContext();
        OutboxMessage row = await context.OutboxMessages.SingleAsync(outbox => outbox.OrderId == orderId, Ct);
        Assert.Equal(activity.Id, row.TraceParent);
        Assert.Equal(55, row.TraceParent!.Length);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static InboundEnvelope NewEnvelope(bool isEdit)
    {
        string platformOrderId = Guid.NewGuid().ToString("N");
        return new InboundEnvelope(platformOrderId, StoreId, "GF-123", isEdit);
    }

    private async Task<long> AddOrderAsync(InboundEnvelope envelope, string payload)
    {
        return await RunAsync(work => work.Orders.AddOrderAsync(Grab, envelope, payload, Ct));
    }

    private static async Task<bool> AddEditAsync(Work work, long orderId, string payload)
    {
        await work.Orders.AddEditVersionAsync(orderId, payload, Ct);
        return true;
    }

    private static async Task<bool> RestartAndAddEditAsync(Work work, InboundEnvelope envelope, string payload)
    {
        long? orderId = await work.Orders.RestartForEditAsync(Grab, envelope.PlatformOrderId, Ct);
        await work.Orders.AddEditVersionAsync(orderId!.Value, payload, Ct);
        return true;
    }

    private static async Task<bool> AddMessageAsync(Work work, long orderId, OrderMessage message)
    {
        await work.Outbox.AddAsync(orderId, message, null, Ct);
        return true;
    }

    /// <summary>
    /// Runs one transaction through the real unit of work, as the service does.
    /// </summary>
    private async Task<T> RunAsync<T>(Func<Work, Task<T>> steps)
    {
        await using RelayDbContext context = database.CreateContext();
        Work work = new(new OrderRepository(context), new OutboxRepository(context));
        RelayUnitOfWork unitOfWork = new(context);

        T result = default!;
        await unitOfWork.RunInTransactionAsync(async _ => { result = await steps(work); }, Ct);
        return result;
    }

    private async Task ScheduleRetryAsync(long orderId)
    {
        await using RelayDbContext context = database.CreateContext();
        await context.Database.ExecuteSqlAsync($"""
            UPDATE dbo.Orders
            SET Status = 'RETRY_SCHEDULED', ReasonCode = 'TIMEOUT', AttemptCount = 3,
                NextTryAt = DATEADD(MINUTE, 5, TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')),
                StatusChangedAt = DATEADD(MINUTE, -1, TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00'))
            WHERE Id = {orderId}
            """, Ct);
    }

    private async Task<DateTimeOffset> StatusChangedAtAsync(long orderId)
    {
        await using RelayDbContext context = database.CreateContext();
        return await context.Orders
            .Where(row => row.Id == orderId)
            .Select(row => row.StatusChangedAt)
            .SingleAsync(Ct);
    }

    private sealed record Work(
        OrderRepository Orders,

        OutboxRepository Outbox
    );
}
