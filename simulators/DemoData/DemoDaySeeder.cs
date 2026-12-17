using System.Data;
using System.Text.Json;
using System.Text.Json.Serialization;
using GrabOrders;
using Microsoft.Data.SqlClient;

namespace DemoData;

/// <summary>
/// Writes the demo day as the rows the order plane itself would have written (M5 design).
/// </summary>
public sealed class DemoDaySeeder
{
    private const string Platform = "grab";

    private const string PosError = "POS_ERROR";

    private const string PosErrorBody = """{"error":"The POS couldn't save the order. Try again later."}""";

    private const string UnknownItemBody = """{"error":"Item ZZBAD1 isn't on the menu."}""";

    private const string EditedItem = "BV001";

    private const int EditedItemPrice = 450;

    private static readonly TimeSpan _sendDelay = TimeSpan.FromMilliseconds(200);

    private static readonly TimeSpan _firstTry = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan _editDelay = TimeSpan.FromMinutes(3);

    private static readonly TimeSpan[] _failedTries = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(11), TimeSpan.FromSeconds(41)];

    private static readonly TimeSpan _retryAhead = TimeSpan.FromMinutes(20);

    private readonly SqlConnection _connection;

    private readonly DemoDayWindow _window;

    private SqlTransaction? _transaction;

    public DemoDaySeeder(SqlConnection connection, DemoDayWindow window)
    {
        _connection = connection;
        _window = window;
    }

    /// <summary>
    /// Sets up the stores, then replaces the day's orders at them, all or nothing.
    /// </summary>
    public async Task<int> SeedAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<DemoOrder> orders = DemoDay.Plan(_window);

        await using var transaction = (SqlTransaction)await _connection.BeginTransactionAsync(cancellationToken);
        _transaction = transaction;

        await SetUpStoresAsync(cancellationToken);
        await DeleteDayAsync(cancellationToken);

        foreach (DemoOrder order in orders)
        {
            await WriteOrderAsync(order, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return orders.Count;
    }

    private async Task SetUpStoresAsync(CancellationToken cancellationToken)
    {
        foreach (DemoStore store in DemoStores.SetUp)
        {
            SqlCommand command = Command("""
                UPDATE dbo.PosCustomers SET Name = @MerchantName, UpdatedAt = @Now
                WHERE  PosCustomerId = @PosCustomerId AND Name <> @MerchantName;
                INSERT dbo.PosCustomers (PosCustomerId, Name, CreatedAt, UpdatedAt)
                SELECT @PosCustomerId, @MerchantName, @Now, @Now
                WHERE  NOT EXISTS (SELECT 1 FROM dbo.PosCustomers WHERE PosCustomerId = @PosCustomerId);

                UPDATE dbo.PosStores SET Name = @StoreName, UpdatedAt = @Now
                WHERE  PosStoreId = @PosStoreId AND Name <> @StoreName;
                INSERT dbo.PosStores (PosStoreId, PosCustomerId, Name, CreatedAt, UpdatedAt)
                SELECT @PosStoreId, @PosCustomerId, @StoreName, @Now, @Now
                WHERE  NOT EXISTS (SELECT 1 FROM dbo.PosStores WHERE PosStoreId = @PosStoreId);

                INSERT dbo.PlatformStores (Platform, PlatformStoreId, PosStoreId, CreatedAt, UpdatedAt)
                SELECT @Platform, @PlatformStoreId, @PosStoreId, @Now, @Now
                WHERE  NOT EXISTS (SELECT 1 FROM dbo.PlatformStores WHERE Platform = @Platform AND PlatformStoreId = @PlatformStoreId);
                """);
            command.Parameters.Add("@PosCustomerId", SqlDbType.Int).Value = store.PosCustomerId;
            command.Parameters.Add("@MerchantName", SqlDbType.NVarChar, 200).Value = store.MerchantName;
            command.Parameters.Add("@PosStoreId", SqlDbType.UniqueIdentifier).Value = store.PosStoreId;
            command.Parameters.Add("@StoreName", SqlDbType.NVarChar, 200).Value = store.Name;
            command.Parameters.Add("@Platform", SqlDbType.VarChar, 20).Value = Platform;
            command.Parameters.Add("@PlatformStoreId", SqlDbType.VarChar, 64).Value = store.PlatformStoreId;
            AddTime(command, "@Now", _window.ClosesAt);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private async Task DeleteDayAsync(CancellationToken cancellationToken)
    {
        SqlCommand command = Command("""
            SELECT Id INTO #DayOrders
            FROM   dbo.Orders
            WHERE  Platform = @Platform
              AND  PlatformStoreId IN (SELECT value FROM STRING_SPLIT(@PlatformStoreIds, ','))
              AND  CreatedAt >= @DayStart AND CreatedAt < @DayEnd;

            DELETE dbo.ProcessingResults WHERE OrderId IN (SELECT Id FROM #DayOrders);
            DELETE dbo.OutboxMessages    WHERE OrderId IN (SELECT Id FROM #DayOrders);
            DELETE dbo.OrderVersions     WHERE OrderId IN (SELECT Id FROM #DayOrders);
            DELETE dbo.Orders            WHERE Id      IN (SELECT Id FROM #DayOrders);
            DROP TABLE #DayOrders;
            """);
        IEnumerable<string> storeIds = DemoStores.All.Select(store => store.PlatformStoreId);
        command.Parameters.Add("@Platform", SqlDbType.VarChar, 20).Value = Platform;
        command.Parameters.Add("@PlatformStoreIds", SqlDbType.VarChar, 1000).Value = string.Join(',', storeIds);
        AddTime(command, "@DayStart", _window.DayStart);
        AddTime(command, "@DayEnd", _window.DayEnd);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task WriteOrderAsync(DemoOrder order, CancellationToken cancellationToken)
    {
        DateTimeOffset received = order.ReceivedAt;
        long orderId = await InsertOrderAsync(order, cancellationToken);
        await InsertVersionAsync(orderId, 1, Payload(order, false, order.Items), received, cancellationToken);
        await InsertMessageAsync(orderId, order, "NEW_ORDER", received, received.Add(_sendDelay), cancellationToken);

        if (order.Outcome == DemoOutcome.InPos)
        {
            await WriteInPosAsync(orderId, order, cancellationToken);
        }
        else if (order.Outcome == DemoOutcome.Failed)
        {
            await WriteFailedAsync(orderId, order, cancellationToken);
        }
        else if (order.Outcome == DemoOutcome.Rejected)
        {
            ResultRow rejected = new(1, "ANSWERED", 422, 1, "REJECTED", "POS_REJECTED", UnknownItemBody, received.Add(_firstTry));
            await InsertResultAsync(orderId, order, rejected, cancellationToken);
        }
        else if (order.Outcome == DemoOutcome.WaitingForSetup)
        {
            ResultRow waiting = new(1, "NOT_CALLED", null, null, "REQUIRE_SETUP", "STORE_NOT_SET_UP", null, received.Add(_firstTry));
            await InsertResultAsync(orderId, order, waiting, cancellationToken);
        }
        else if (order.Outcome == DemoOutcome.Retrying)
        {
            await WriteRetryingAsync(orderId, order, cancellationToken);
        }
    }

    private async Task WriteInPosAsync(long orderId, DemoOrder order, CancellationToken cancellationToken)
    {
        DateTimeOffset received = order.ReceivedAt;
        ResultRow created = new(1, "ANSWERED", 201, 1, "COMPLETED", null, null, received.Add(_firstTry));
        await InsertResultAsync(orderId, order, created, cancellationToken);

        if (!order.IsEdited)
        {
            return;
        }

        DateTimeOffset edited = received.Add(_editDelay);
        List<SampleItem> items = [.. order.Items, new SampleItem(EditedItem, 1, EditedItemPrice, "", false)];
        await InsertVersionAsync(orderId, 2, Payload(order, true, items), edited, cancellationToken);
        await InsertMessageAsync(orderId, order, "EDIT", edited, edited.Add(_sendDelay), cancellationToken);
        ResultRow updated = new(2, "ANSWERED", 200, 1, "COMPLETED", null, null, edited.Add(_firstTry));
        await InsertResultAsync(orderId, order, updated, cancellationToken);
    }

    private async Task WriteFailedAsync(long orderId, DemoOrder order, CancellationToken cancellationToken)
    {
        for (int index = 0; index < _failedTries.Length; index++)
        {
            DateTimeOffset triedAt = order.ReceivedAt.Add(_failedTries[index]);
            short attempt = (short)(index + 1);
            bool isLast = index == _failedTries.Length - 1;
            string status = "RETRY_SCHEDULED";

            if (isLast)
            {
                status = "FAILED";
            }

            ResultRow result = new(1, "ANSWERED", 500, attempt, status, PosError, PosErrorBody, triedAt);
            await InsertResultAsync(orderId, order, result, cancellationToken);

            if (!isLast)
            {
                DateTimeOffset nextTry = order.ReceivedAt.Add(_failedTries[index + 1]);
                await InsertMessageAsync(orderId, order, "RETRY", triedAt, nextTry, nextTry, cancellationToken);
            }
        }
    }

    /// <summary>
    /// The next try is an unsent outbox row, so the sweep sends it and the order drains by itself.
    /// </summary>
    private async Task WriteRetryingAsync(long orderId, DemoOrder order, CancellationToken cancellationToken)
    {
        DateTimeOffset triedAt = order.ReceivedAt.Add(_firstTry);
        ResultRow result = new(1, "ANSWERED", 500, 1, "RETRY_SCHEDULED", PosError, PosErrorBody, triedAt);
        await InsertResultAsync(orderId, order, result, cancellationToken);
        await InsertMessageAsync(orderId, order, "RETRY", triedAt, NextTryAt(), null, cancellationToken);
    }

    private async Task<long> InsertOrderAsync(DemoOrder order, CancellationToken cancellationToken)
    {
        OrderState state = StateOf(order);
        SqlCommand command = Command("""
            INSERT dbo.Orders (Platform, PlatformOrderId, PlatformShortOrderNumber, PlatformStoreId, PosCustomerId, PosStoreId, PosOrderId,
                               Status, ReasonCode, StatusChangedAt, AttemptCount, NextTryAt, RerunCount, SyncedVersion, CreatedAt)
            OUTPUT inserted.Id
            VALUES (@Platform, @PlatformOrderId, @ShortOrderNumber, @PlatformStoreId, @PosCustomerId, @PosStoreId, @PosOrderId,
                    @Status, @ReasonCode, @StatusChangedAt, @AttemptCount, @NextTryAt, 0, @SyncedVersion, @CreatedAt);
            """);
        command.Parameters.Add("@Platform", SqlDbType.VarChar, 20).Value = Platform;
        command.Parameters.Add("@PlatformOrderId", SqlDbType.VarChar, 64).Value = order.PlatformOrderId;
        command.Parameters.Add("@ShortOrderNumber", SqlDbType.VarChar, 32).Value = order.ShortOrderNumber;
        command.Parameters.Add("@PlatformStoreId", SqlDbType.VarChar, 64).Value = order.Store.PlatformStoreId;
        command.Parameters.Add("@PosCustomerId", SqlDbType.Int).Value = Nullable(state.PosCustomerId);
        command.Parameters.Add("@PosStoreId", SqlDbType.UniqueIdentifier).Value = Nullable(state.PosStoreId);
        command.Parameters.Add("@PosOrderId", SqlDbType.Int).Value = Nullable(state.PosOrderId);
        command.Parameters.Add("@Status", SqlDbType.VarChar, 20).Value = state.Status;
        command.Parameters.Add("@ReasonCode", SqlDbType.VarChar, 40).Value = Nullable(state.ReasonCode);
        command.Parameters.Add("@AttemptCount", SqlDbType.SmallInt).Value = state.AttemptCount;
        command.Parameters.Add("@SyncedVersion", SqlDbType.SmallInt).Value = Nullable(state.SyncedVersion);
        AddTime(command, "@StatusChangedAt", state.StatusChangedAt);
        AddTime(command, "@NextTryAt", state.NextTryAt);
        AddTime(command, "@CreatedAt", order.ReceivedAt);

        object? id = await command.ExecuteScalarAsync(cancellationToken);
        return (long)id!;
    }

    private OrderState StateOf(DemoOrder order)
    {
        DemoStore store = order.Store;
        DateTimeOffset received = order.ReceivedAt;
        DateTimeOffset firstTry = received.Add(_firstTry);

        if (order.Outcome == DemoOutcome.InPos && order.IsEdited)
        {
            return new OrderState("COMPLETED", null, received.Add(_editDelay).Add(_firstTry), 1, null, store.PosCustomerId, store.PosStoreId, order.PosOrderId, 2);
        }

        if (order.Outcome == DemoOutcome.InPos)
        {
            return new OrderState("COMPLETED", null, firstTry, 1, null, store.PosCustomerId, store.PosStoreId, order.PosOrderId, 1);
        }

        if (order.Outcome == DemoOutcome.Failed)
        {
            DateTimeOffset lastTry = received.Add(_failedTries[^1]);
            return new OrderState("FAILED", PosError, lastTry, 3, null, store.PosCustomerId, store.PosStoreId, null, null);
        }

        if (order.Outcome == DemoOutcome.Rejected)
        {
            return new OrderState("REJECTED", "POS_REJECTED", firstTry, 1, null, store.PosCustomerId, store.PosStoreId, null, null);
        }

        if (order.Outcome == DemoOutcome.WaitingForSetup)
        {
            return new OrderState("REQUIRE_SETUP", "STORE_NOT_SET_UP", firstTry, 0, null, null, null, null, null);
        }

        if (order.Outcome == DemoOutcome.Retrying)
        {
            return new OrderState("RETRY_SCHEDULED", PosError, firstTry, 1, NextTryAt(), store.PosCustomerId, store.PosStoreId, null, null);
        }

        return new OrderState("QUEUED", null, received.Add(_sendDelay), 0, null, null, null, null, null);
    }

    private DateTimeOffset NextTryAt()
    {
        return _window.ClosesAt.Add(_retryAhead);
    }

    private async Task InsertVersionAsync(long orderId, short version, string payload, DateTimeOffset createdAt, CancellationToken cancellationToken)
    {
        SqlCommand command = Command("""
            INSERT dbo.OrderVersions (OrderId, Version, IsEdit, RawPayload, CreatedAt)
            VALUES (@OrderId, @Version, @IsEdit, @RawPayload, @CreatedAt);
            """);
        command.Parameters.Add("@OrderId", SqlDbType.BigInt).Value = orderId;
        command.Parameters.Add("@Version", SqlDbType.SmallInt).Value = version;
        command.Parameters.Add("@IsEdit", SqlDbType.Bit).Value = version > 1;
        command.Parameters.Add("@RawPayload", SqlDbType.NVarChar, -1).Value = payload;
        AddTime(command, "@CreatedAt", createdAt);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private Task InsertMessageAsync(long orderId, DemoOrder order, string processingType, DateTimeOffset createdAt, DateTimeOffset submittedAt, CancellationToken cancellationToken)
    {
        return InsertMessageAsync(orderId, order, processingType, createdAt, createdAt, submittedAt, cancellationToken);
    }

    private async Task InsertMessageAsync(long orderId, DemoOrder order, string processingType, DateTimeOffset createdAt, DateTimeOffset scheduledAt, DateTimeOffset? submittedAt, CancellationToken cancellationToken)
    {
        OutboxBodyDto message = new(Platform, order.PlatformOrderId, order.ShortOrderNumber, processingType);
        string body = JsonSerializer.Serialize(message);
        SqlCommand command = Command("""
            INSERT dbo.OutboxMessages (OrderId, ProcessingType, Body, ScheduledAt, SubmittedAt, SendFailureCount, CreatedAt)
            VALUES (@OrderId, @ProcessingType, @Body, @ScheduledAt, @SubmittedAt, 0, @CreatedAt);
            """);
        command.Parameters.Add("@OrderId", SqlDbType.BigInt).Value = orderId;
        command.Parameters.Add("@ProcessingType", SqlDbType.VarChar, 20).Value = processingType;
        command.Parameters.Add("@Body", SqlDbType.NVarChar, -1).Value = body;
        AddTime(command, "@ScheduledAt", scheduledAt);
        AddTime(command, "@SubmittedAt", submittedAt);
        AddTime(command, "@CreatedAt", createdAt);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task InsertResultAsync(long orderId, DemoOrder order, ResultRow result, CancellationToken cancellationToken)
    {
        SqlCommand command = Command("""
            INSERT dbo.ProcessingResults (OrderId, Version, PosCall, PosHttpResponseStatusCode, IdempotencyKey, PosCallDurationMs,
                                          ResultStatus, ReasonCode, AttemptNumber, ErrorDetail, CreatedAt)
            VALUES (@OrderId, @Version, @PosCall, @StatusCode, @IdempotencyKey, @DurationMs,
                    @ResultStatus, @ReasonCode, @AttemptNumber, @ErrorDetail, @CreatedAt);
            """);
        object idempotencyKey = DBNull.Value;
        object durationMs = DBNull.Value;

        if (result.PosCall != "NOT_CALLED")
        {
            idempotencyKey = $"grab:{order.PlatformOrderId}:v{result.Version}:r0";
            durationMs = DurationOf(order, result);
        }

        command.Parameters.Add("@OrderId", SqlDbType.BigInt).Value = orderId;
        command.Parameters.Add("@Version", SqlDbType.SmallInt).Value = result.Version;
        command.Parameters.Add("@PosCall", SqlDbType.VarChar, 20).Value = result.PosCall;
        command.Parameters.Add("@StatusCode", SqlDbType.SmallInt).Value = Nullable(result.StatusCode);
        command.Parameters.Add("@IdempotencyKey", SqlDbType.VarChar, 200).Value = idempotencyKey;
        command.Parameters.Add("@DurationMs", SqlDbType.Int).Value = durationMs;
        command.Parameters.Add("@ResultStatus", SqlDbType.VarChar, 20).Value = result.ResultStatus;
        command.Parameters.Add("@ReasonCode", SqlDbType.VarChar, 40).Value = Nullable(result.ReasonCode);
        command.Parameters.Add("@AttemptNumber", SqlDbType.SmallInt).Value = Nullable(result.AttemptNumber);
        command.Parameters.Add("@ErrorDetail", SqlDbType.NVarChar, 2000).Value = Nullable(result.ErrorDetail);
        AddTime(command, "@CreatedAt", result.CreatedAt);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// A believable POS call time that stays the same for the same order and try.
    /// </summary>
    private static int DurationOf(DemoOrder order, ResultRow result)
    {
        int seed = HashCode.Combine(order.PlatformOrderId, result.Version, result.AttemptNumber);
        Random random = new(seed);
        return random.Next(120, 650);
    }

    private static string Payload(DemoOrder order, bool isEdit, IReadOnlyList<SampleItem> items)
    {
        GrabOrderDetails details = new(order.PlatformOrderId, order.Store.PlatformStoreId, order.ShortOrderNumber, order.ReceivedAt, order.ReceiverName, order.ReceiverPhone, isEdit, items);
        return GrabOrderSamples.Order(details);
    }

    private SqlCommand Command(string sql)
    {
        return new SqlCommand(sql, _connection, _transaction);
    }

    private static void AddTime(SqlCommand command, string name, DateTimeOffset? time)
    {
        SqlParameter parameter = command.Parameters.Add(name, SqlDbType.DateTimeOffset);
        parameter.Scale = 3;
        parameter.Value = Nullable(time);
    }

    private static object Nullable(object? value)
    {
        if (value is null)
        {
            return DBNull.Value;
        }

        return value;
    }

    /// <summary>
    /// The order plane's queue message, as its outbox stores it (data model, OutboxMessages).
    /// </summary>
    private sealed record OutboxBodyDto(
        [property: JsonPropertyName("platform")]
        string Platform,

        [property: JsonPropertyName("platformOrderId")]
        string PlatformOrderId,

        [property: JsonPropertyName("platformShortOrderNumber")]
        string PlatformShortOrderNumber,

        [property: JsonPropertyName("processingType")]
        string ProcessingType
    );

    private sealed record OrderState(
        string Status,

        string? ReasonCode,

        DateTimeOffset StatusChangedAt,

        short AttemptCount,

        DateTimeOffset? NextTryAt,

        int? PosCustomerId,

        Guid? PosStoreId,

        int? PosOrderId,

        short? SyncedVersion
    );

    private sealed record ResultRow(
        short Version,

        string PosCall,

        short? StatusCode,

        short? AttemptNumber,

        string ResultStatus,

        string? ReasonCode,

        string? ErrorDetail,

        DateTimeOffset CreatedAt
    );
}
