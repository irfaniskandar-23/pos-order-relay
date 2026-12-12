using Microsoft.Data.SqlClient;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Adapters.Sql.Tables;
using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// The portal's System status view: schema bound, and reading the right rows (data model, ops schema).
/// </summary>
public sealed class SystemStatusViewTests(RelayDatabase database)
{
    private const string SchemaBoundQuery = """
        SELECT CAST(is_schema_bound AS varchar(1)) FROM sys.sql_modules
        WHERE object_id = OBJECT_ID('ops.' + @table)
        """;

    private static readonly DateTimeOffset _farFuture = new(2099, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task The_view_is_schema_bound()
    {
        List<string> found = await database.ReadTextAsync(SchemaBoundQuery, "SystemStatus");

        Assert.Equal(["1"], found);
    }

    [Fact]
    public async Task The_newest_order_is_the_last_order_received()
    {
        await using (RelayDbContext context = database.CreateContext())
        {
            Order order = new()
            {
                Platform = "grab",
                PlatformOrderId = Guid.NewGuid().ToString("N"),
                PlatformStoreId = "1-CYNGRUNGSBCCC",
                Status = OrderStatus.Received,
                StatusChangedAt = _farFuture,
                CreatedAt = _farFuture,
            };
            context.Orders.Add(order);
            await context.SaveChangesAsync(Ct);
        }

        object? received = await ReadAsync("LastOrderReceivedAt");

        Assert.Equal(_farFuture, received);
    }

    [Fact]
    public async Task An_open_breaker_counts_as_a_store_with_the_POS_down()
    {
        int before = (int)(await ReadAsync("StoresWithPosDown"))!;

        await AddOpenBreakerAsync();

        int after = (int)(await ReadAsync("StoresWithPosDown"))!;
        Assert.True(after >= before + 1);
    }

    private async Task AddOpenBreakerAsync()
    {
        int posCustomerId = Random.Shared.Next(100_000, int.MaxValue);
        var posStoreId = Guid.NewGuid();

        await using RelayDbContext context = database.CreateContext();
        context.PosCustomers.Add(new PosCustomer { PosCustomerId = posCustomerId, Name = "Test customer" });
        context.PosStores.Add(new PosStore { PosStoreId = posStoreId, PosCustomerId = posCustomerId, Name = "Test store" });
        context.PosStoreBreakers.Add(new PosStoreBreaker
        {
            PosStoreId = posStoreId,
            IsOpen = true,
            ConsecutiveFailureCount = 5,
            OpenedAt = _farFuture,
            NextHealthCheckAt = _farFuture,
        });
        await context.SaveChangesAsync(Ct);
    }

    private async Task<object?> ReadAsync(string column)
    {
        await using SqlConnection connection = new(database.ConnectionString);
        await connection.OpenAsync(Ct);

        await using SqlCommand command = new($"SELECT {column} FROM ops.SystemStatus", connection);
        object? value = await command.ExecuteScalarAsync(Ct);

        return value;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
