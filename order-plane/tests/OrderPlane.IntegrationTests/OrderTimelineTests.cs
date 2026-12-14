using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Adapters.Sql.Tables;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// The portal's order timeline: schema bound, with one event per version, message and result (data model, ops schema).
/// </summary>
public sealed class OrderTimelineTests(RelayDatabase database)
{
    private static readonly DateTimeOffset _receivedAt = new(2026, 12, 12, 4, 58, 10, TimeSpan.Zero);

    [Fact]
    public async Task The_view_is_schema_bound()
    {
        string? found = await ReadRowAsync(
            "SELECT CAST(is_schema_bound AS varchar(1)) FROM sys.sql_modules WHERE object_id = OBJECT_ID('ops.OrderTimeline')");

        Assert.Equal("1", found);
    }

    [Fact]
    public async Task A_version_its_message_and_its_result_are_three_events()
    {
        long orderId = await AddOrderWithOneTryAsync();

        string? events = await ReadRowAsync($"""
            SELECT STRING_AGG(CONCAT(EventType, ':', Version, ':', ProcessingType, ':', PosHttpResponseStatusCode, ':', ReasonCode, ':', AttemptNumber), '|')
                   WITHIN GROUP (ORDER BY EventAt)
            FROM ops.OrderTimeline WHERE OrderId = {orderId}
            """);

        Assert.Equal("VERSION_RECEIVED:1::::|MESSAGE_QUEUED::NEW_ORDER:::|RESULT:1::503:POS_ERROR:1", events);
    }

    private async Task<long> AddOrderWithOneTryAsync()
    {
        string payload = """{"orderID":"timeline"}""";
        var order = new Order
        {
            Platform = "grab",
            PlatformOrderId = Guid.NewGuid().ToString("N"),
            PlatformStoreId = "1-TIMELINE",
            Status = OrderStatus.RetryScheduled,
            StatusChangedAt = _receivedAt.AddSeconds(3),
            NextTryAt = _receivedAt.AddMinutes(5),
            AttemptCount = 1,
            ReasonCode = ReasonCodes.PosError,
            CreatedAt = _receivedAt,
        };

        await using RelayDbContext context = database.CreateContext();
        context.Orders.Add(order);
        await context.SaveChangesAsync(Ct);

        context.OrderVersions.Add(new OrderVersion
        {
            OrderId = order.Id,
            Version = 1,
            RawPayload = payload,
            PayloadHash = SHA256.HashData(Encoding.UTF8.GetBytes(payload)),
            CreatedAt = _receivedAt,
        });
        context.OutboxMessages.Add(new OutboxMessage
        {
            OrderId = order.Id,
            ProcessingType = ProcessingType.NewOrder,
            Body = """{"processingType":"NEW_ORDER"}""",
            ScheduledAt = _receivedAt.AddSeconds(1),
            CreatedAt = _receivedAt.AddSeconds(1),
        });
        await context.SaveChangesAsync(Ct);

        context.ProcessingResults.Add(new ProcessingResult
        {
            OrderId = order.Id,
            Version = 1,
            PosCall = PosCall.Answered,
            PosHttpResponseStatusCode = 503,
            IdempotencyKey = "grab:timeline:v1:r0",
            PosCallDurationMs = 2100,
            ResultStatus = OrderStatus.RetryScheduled,
            ReasonCode = ReasonCodes.PosError,
            AttemptNumber = 1,
            CreatedAt = _receivedAt.AddSeconds(3),
        });
        await context.SaveChangesAsync(Ct);

        return order.Id;
    }

    private async Task<string?> ReadRowAsync(string sql)
    {
        await using SqlConnection connection = new(database.ConnectionString);
        await connection.OpenAsync(Ct);

        await using SqlCommand command = new(sql, connection);
        object? value = await command.ExecuteScalarAsync(Ct);

        return value as string;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
