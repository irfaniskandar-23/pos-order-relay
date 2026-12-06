using OrderPlane.Functions.Data;
using Xunit;

namespace OrderPlane.IntegrationTests;

// Rows that keep every rule, for a test to save as they are or break in one way.
internal static class TestRows
{
    public static Order NewOrder() => new()
    {
        Platform = "grab",
        PlatformOrderId = Guid.NewGuid().ToString("N"),
        PlatformStoreId = "1-CYNGRUNGSBCCC",
        Status = OrderStatus.Received,
    };

    public static OrderVersion NewVersion(long orderId, string rawPayload = """{"orderID":"123-CYNKLPCVRN5"}""") => new()
    {
        OrderId = orderId,
        Version = 1,
        IsEdit = false,
        RawPayload = rawPayload,
    };

    // An order with its first version, saved, for the tables that point to them.
    public static async Task<Order> SaveOrderWithVersionAsync(RelayDatabase database)
    {
        await using RelayDbContext db = database.NewContext();
        Order order = NewOrder();
        db.Orders.Add(order);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        db.OrderVersions.Add(NewVersion(order.Id));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return order;
    }

    // A merchant with one store, saved.
    public static async Task<PosStore> SaveStoreAsync(RelayDatabase database)
    {
        await using RelayDbContext db = database.NewContext();
        var customer = new PosCustomer { PosCustomerId = database.NextNumber(), Name = "Kopitiam Sdn Bhd" };
        var store = new PosStore { PosStoreId = Guid.NewGuid(), PosCustomerId = customer.PosCustomerId, Name = "Kopitiam Bangsar" };
        db.PosCustomers.Add(customer);
        db.PosStores.Add(store);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return store;
    }
}
