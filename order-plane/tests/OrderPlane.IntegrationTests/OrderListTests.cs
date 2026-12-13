using Microsoft.Data.SqlClient;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Adapters.Sql.Tables;
using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// The portal's order list: the store looked up live, and Stuck worked out from the margins (data model, ops schema).
/// </summary>
public sealed class OrderListTests(RelayDatabase database)
{
    private const string OrderListAtNow = "ops.OrderList('2026-12-12T05:00:00+00:00', 600, 600)";

    private static readonly DateTimeOffset _now = new(2026, 12, 12, 5, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task An_order_whose_store_is_not_saved_yet_shows_the_store_from_setup()
    {
        int posCustomerId = Random.Shared.Next(100_000, int.MaxValue);
        var posStoreId = Guid.NewGuid();
        string platformStoreId = NewPlatformStoreId();
        await using (RelayDbContext context = database.CreateContext())
        {
            context.PosCustomers.Add(new PosCustomer { PosCustomerId = posCustomerId, Name = "Iskandar Chicken Wings" });
            context.PosStores.Add(new PosStore { PosStoreId = posStoreId, PosCustomerId = posCustomerId, Name = "Demo Store KL" });
            context.PlatformStores.Add(new PlatformStore { Platform = "grab", PlatformStoreId = platformStoreId, PosStoreId = posStoreId, CreatedAt = _now, UpdatedAt = _now });
            await context.SaveChangesAsync(Ct);
        }

        Order order = NewOrder(platformStoreId, OrderStatus.Received, _now);
        await AddOrderAsync(order);

        string? row = await ReadRowAsync(
            $"SELECT CONCAT(PosCustomerId, '|', MerchantName, '|', StoreName) FROM {OrderListAtNow} WHERE PlatformOrderId = '{order.PlatformOrderId}'");

        Assert.Equal($"{posCustomerId}|Iskandar Chicken Wings|Demo Store KL", row);
    }

    [Theory]
    [InlineData(11, "1")]
    [InlineData(9, "0")]
    public async Task A_received_order_is_stuck_only_past_the_margin(int minutesSinceChange, string isStuck)
    {
        Order order = NewOrder(NewPlatformStoreId(), OrderStatus.Received, _now.AddMinutes(-minutesSinceChange));
        await AddOrderAsync(order);

        string? row = await ReadRowAsync(
            $"SELECT CAST(IsStuck AS varchar(1)) FROM {OrderListAtNow} WHERE PlatformOrderId = '{order.PlatformOrderId}'");

        Assert.Equal(isStuck, row);
    }

    [Theory]
    [InlineData(11, "1")]
    [InlineData(9, "0")]
    public async Task A_retry_is_stuck_only_past_its_next_try_and_the_margin(int minutesSinceNextTry, string isStuck)
    {
        Order order = NewOrder(NewPlatformStoreId(), OrderStatus.RetryScheduled, _now.AddMinutes(-30));
        order.ReasonCode = ReasonCodes.PosError;
        order.NextTryAt = _now.AddMinutes(-minutesSinceNextTry);
        await AddOrderAsync(order);

        string? row = await ReadRowAsync(
            $"SELECT CAST(IsStuck AS varchar(1)) FROM {OrderListAtNow} WHERE PlatformOrderId = '{order.PlatformOrderId}'");

        Assert.Equal(isStuck, row);
    }

    private static string NewPlatformStoreId()
    {
        return Guid.NewGuid().ToString("N")[..20];
    }

    private static Order NewOrder(string platformStoreId, OrderStatus status, DateTimeOffset statusChangedAt)
    {
        return new Order
        {
            Platform = "grab",
            PlatformOrderId = Guid.NewGuid().ToString("N"),
            PlatformStoreId = platformStoreId,
            Status = status,
            StatusChangedAt = statusChangedAt,
            CreatedAt = statusChangedAt,
        };
    }

    private async Task AddOrderAsync(Order order)
    {
        await using RelayDbContext context = database.CreateContext();
        context.Orders.Add(order);
        await context.SaveChangesAsync(Ct);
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
