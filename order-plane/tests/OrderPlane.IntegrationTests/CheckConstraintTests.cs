using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Data;
using Xunit;

namespace OrderPlane.IntegrationTests;

// ADR-0021, data model tests: the check constraints refuse impossible states. Each case starts from a row
// that keeps every rule, breaks exactly one, and expects that rule's constraint by name.
public class CheckConstraintTests(RelayDatabase database)
{
    private static readonly DateTimeOffset _soon = DateTimeOffset.UtcNow.AddMinutes(5);

    private static readonly Dictionary<string, (string Check, Action<Order> BreakRule)> _impossibleOrders = new()
    {
        ["a retry with no reason"] = ("CK_Orders_ReasonCode", RetryWithNoReason),
        ["a received order with a reason"] = ("CK_Orders_ReasonCode", order => order.ReasonCode = "TIMEOUT"),
        ["a retry with no next try"] = ("CK_Orders_NextTryAt", RetryWithNoNextTry),
        ["a queued order with a next try"] = ("CK_Orders_NextTryAt", QueuedWithANextTry),
        ["a completed order with no POS order or synced version"] = ("CK_Orders_Completed", order => order.Status = OrderStatus.Completed),
        ["a negative attempt count"] = ("CK_Orders_AttemptCount", order => order.AttemptCount = -1),
        ["a time that isn't in UTC"] = ("CK_Orders_CreatedAt_Utc", order => order.CreatedAt = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8))),
    };

    public static TheoryData<string> ImpossibleOrders => new(_impossibleOrders.Keys);

    private static void RetryWithNoReason(Order order)
    {
        order.Status = OrderStatus.RetryScheduled;
        order.NextTryAt = _soon;
    }

    private static void RetryWithNoNextTry(Order order)
    {
        order.Status = OrderStatus.RetryScheduled;
        order.ReasonCode = "TIMEOUT";
    }

    private static void QueuedWithANextTry(Order order)
    {
        order.Status = OrderStatus.Queued;
        order.NextTryAt = _soon;
    }

    [Fact]
    public async Task Rows_that_keep_every_rule_are_saved()
    {
        Order order = await TestRows.SaveOrderWithVersionAsync(database);
        PosStore store = await TestRows.SaveStoreAsync(database);

        await using RelayDbContext db = database.NewContext();
        db.ProcessingResults.Add(NewResult(order.Id));
        db.OutboxMessages.Add(NewMessage(order.Id, """{"processingType":"NEW_ORDER"}"""));
        db.PosStoreBreakers.Add(new PosStoreBreaker { PosStoreId = store.PosStoreId });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [MemberData(nameof(ImpossibleOrders))]
    public async Task An_order_in_an_impossible_state_is_refused(string state)
    {
        (string check, Action<Order> breakRule) = _impossibleOrders[state];
        Order order = TestRows.NewOrder();
        breakRule(order);

        await AssertRefusedAsync(check, db => db.Orders.Add(order));
    }

    [Fact]
    public async Task An_order_with_a_customer_but_no_store_is_refused()
    {
        PosStore store = await TestRows.SaveStoreAsync(database);
        Order order = TestRows.NewOrder();
        order.PosCustomerId = store.PosCustomerId;

        await AssertRefusedAsync("CK_Orders_PosStore", db => db.Orders.Add(order));
    }

    [Fact]
    public async Task A_second_version_that_isnt_an_edit_is_refused()
    {
        Order order = await TestRows.SaveOrderWithVersionAsync(database);
        OrderVersion resend = TestRows.NewVersion(order.Id, """{"orderID":"123-CYNKLPCVRN5","resent":true}""");
        resend.Version = 2;

        await AssertRefusedAsync("CK_OrderVersions_IsEdit", db => db.OrderVersions.Add(resend));
    }

    [Fact]
    public async Task A_result_that_wasnt_a_POS_call_but_has_a_status_code_is_refused()
    {
        Order order = await TestRows.SaveOrderWithVersionAsync(database);
        ProcessingResult result = NewResult(order.Id);
        result.PosHttpResponseStatusCode = 500;

        await AssertRefusedAsync("CK_ProcessingResults_PosCall", db => db.ProcessingResults.Add(result));
    }

    [Fact]
    public async Task An_answered_result_with_no_status_code_is_refused()
    {
        Order order = await TestRows.SaveOrderWithVersionAsync(database);
        ProcessingResult result = NewResult(order.Id);
        result.PosCall = PosCall.Answered;
        result.IdempotencyKey = $"grab:{order.PlatformOrderId}:v1:r0";
        result.PosCallDurationMs = 350;
        result.AttemptNumber = 1;

        await AssertRefusedAsync("CK_ProcessingResults_PosCall", db => db.ProcessingResults.Add(result));
    }

    [Fact]
    public async Task A_failed_result_with_no_reason_is_refused()
    {
        Order order = await TestRows.SaveOrderWithVersionAsync(database);
        ProcessingResult result = NewResult(order.Id);
        result.ReasonCode = null;

        await AssertRefusedAsync("CK_ProcessingResults_ReasonCode", db => db.ProcessingResults.Add(result));
    }

    [Fact]
    public async Task An_outbox_body_whose_processing_type_differs_from_the_column_is_refused()
    {
        Order order = await TestRows.SaveOrderWithVersionAsync(database);

        await AssertRefusedAsync("CK_OutboxMessages_Body", db => db.OutboxMessages.Add(NewMessage(order.Id, """{"processingType":"RETRY"}""")));
    }

    [Fact]
    public async Task An_open_breaker_with_no_health_check_time_is_refused()
    {
        PosStore store = await TestRows.SaveStoreAsync(database);
        var breaker = new PosStoreBreaker { PosStoreId = store.PosStoreId, IsOpen = true, OpenedAt = DateTimeOffset.UtcNow };

        await AssertRefusedAsync("CK_PosStoreBreakers_IsOpen", db => db.PosStoreBreakers.Add(breaker));
    }

    // A run that stopped before calling the POS: the store isn't set up.
    private static ProcessingResult NewResult(long orderId) => new()
    {
        OrderId = orderId,
        Version = 1,
        PosCall = PosCall.NotCalled,
        ResultStatus = OrderStatus.RequireSetup,
        ReasonCode = "STORE_NOT_SET_UP",
    };

    private static OutboxMessage NewMessage(long orderId, string body) => new()
    {
        OrderId = orderId,
        ProcessingType = ProcessingType.NewOrder,
        Body = body,
    };

    private async Task AssertRefusedAsync(string check, Action<RelayDbContext> add)
    {
        await using RelayDbContext db = database.NewContext();
        add(db);

        DbUpdateException refused = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
        SqlException error = Assert.IsType<SqlException>(refused.InnerException);
        Assert.Equal(547, error.Number);
        Assert.Contains($"\"{check}\"", error.Message);
    }
}
