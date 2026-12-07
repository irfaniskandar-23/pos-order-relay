using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Adapters.Sql.Tables;
using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// The payload is stored exactly as sent, and SQL computes its hash (data model: OrderVersions, DBA notes).
/// </summary>
public sealed class PayloadTests(RelayDatabase database)
{
    private const string HashColumnQuery = """
        SELECT CONCAT(c.is_nullable, cc.is_persisted)
        FROM sys.columns c
        JOIN sys.computed_columns cc ON cc.object_id = c.object_id AND cc.column_id = c.column_id
        WHERE c.object_id = OBJECT_ID('dbo.' + @table) AND c.name = @column
        """;

    [Fact]
    public async Task A_payload_keeps_its_bytes_and_its_hash()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string platformOrderId = Guid.NewGuid().ToString("N");
        string rawPayload = $$"""{"orderID":"{{platformOrderId}}","merchantName":"新口味茶餐室"}""";

        long orderId = await SaveOrderWithPayloadAsync(platformOrderId, rawPayload, ct);

        await using RelayDbContext context = database.CreateContext();
        OrderVersion saved = await context.OrderVersions.SingleAsync(version => version.OrderId == orderId, ct);
        byte[] expectedHash = SHA256.HashData(Encoding.UTF8.GetBytes(rawPayload));
        Assert.Equal(rawPayload, saved.RawPayload);
        Assert.Equal(expectedHash, saved.PayloadHash);
    }

    [Fact]
    public async Task The_hash_column_is_persisted_and_not_null()
    {
        List<string> found = await database.ReadTextAsync(HashColumnQuery, "OrderVersions", "PayloadHash");

        Assert.Equal(["01"], found);
    }

    private async Task<long> SaveOrderWithPayloadAsync(string platformOrderId, string rawPayload, CancellationToken ct)
    {
        await using RelayDbContext context = database.CreateContext();

        Order order = new()
        {
            Platform = "grab",
            PlatformOrderId = platformOrderId,
            PlatformStoreId = "1-CYNGRUNGSBCCC",
            Status = OrderStatus.Received,
        };
        context.Orders.Add(order);
        await context.SaveChangesAsync(ct);

        OrderVersion version = new()
        {
            OrderId = order.Id,
            Version = 1,
            IsEdit = false,
            RawPayload = rawPayload,
        };
        context.OrderVersions.Add(version);
        await context.SaveChangesAsync(ct);

        return order.Id;
    }
}
