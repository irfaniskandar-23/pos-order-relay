using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Adapters.Sql.Tables;
using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// The portal's stored payloads, one row per version: schema bound, and read raw for the portal to mask (data model, ops schema).
/// </summary>
public sealed class OrderPayloadsViewTests(RelayDatabase database)
{
    private static readonly DateTimeOffset _receivedAt = new(2026, 12, 12, 4, 58, 10, TimeSpan.Zero);

    [Fact]
    public async Task The_view_is_schema_bound()
    {
        string? found = await ReadRowAsync(
            "SELECT CAST(is_schema_bound AS varchar(1)) FROM sys.sql_modules WHERE object_id = OBJECT_ID('ops.OrderPayloads')");

        Assert.Equal("1", found);
    }

    [Fact]
    public async Task Each_version_has_its_own_payload()
    {
        long orderId = await AddOrderWithTwoVersionsAsync();

        string? rows = await ReadRowAsync($"""
            SELECT STRING_AGG(CONCAT(Version, ':', CAST(IsEdit AS varchar(1)), ':', RawPayload), '|') WITHIN GROUP (ORDER BY Version)
            FROM ops.OrderPayloads WHERE OrderId = {orderId}
            """);

        Assert.Equal("""1:0:{"v":1}|2:1:{"v":2}""", rows);
    }

    private async Task<long> AddOrderWithTwoVersionsAsync()
    {
        var order = new Order
        {
            Platform = "grab",
            PlatformOrderId = Guid.NewGuid().ToString("N"),
            PlatformStoreId = "1-PAYLOADS",
            Status = OrderStatus.Received,
            StatusChangedAt = _receivedAt,
            CreatedAt = _receivedAt,
        };

        await using RelayDbContext context = database.CreateContext();
        context.Orders.Add(order);
        await context.SaveChangesAsync(Ct);

        context.OrderVersions.Add(NewVersion(order.Id, 1, """{"v":1}"""));
        context.OrderVersions.Add(NewVersion(order.Id, 2, """{"v":2}"""));
        await context.SaveChangesAsync(Ct);

        return order.Id;
    }

    private static OrderVersion NewVersion(long orderId, short version, string payload)
    {
        return new OrderVersion
        {
            OrderId = orderId,
            Version = version,
            IsEdit = version > 1,
            RawPayload = payload,
            PayloadHash = SHA256.HashData(Encoding.UTF8.GetBytes(payload)),
            CreatedAt = _receivedAt.AddMinutes(version),
        };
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
