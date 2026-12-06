using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Data;
using Xunit;

namespace OrderPlane.IntegrationTests;

// ADR-0021, data model tests: duplicate handling treats both error 2627 (a UNIQUE constraint) and error 2601
// (a unique index) as "already stored", and nothing else.
public class DuplicateKeyTests(RelayDatabase database)
{
    [Fact]
    public async Task A_resent_order_hits_the_unique_constraint_and_counts_as_already_stored()
    {
        Order first = await SaveAsync(TestRows.NewOrder());
        Order resend = TestRows.NewOrder();
        resend.PlatformOrderId = first.PlatformOrderId;

        DbUpdateException refused = await RefusedAsync(db => db.Orders.Add(resend));

        Assert.Equal(2627, Assert.IsType<SqlException>(refused.InnerException).Number);
        Assert.True(refused.IsDuplicateKey());
    }

    [Fact]
    public async Task A_second_order_for_one_POS_order_hits_the_unique_index_and_counts_as_already_stored()
    {
        PosStore store = await TestRows.SaveStoreAsync(database);
        int posOrderId = database.NextNumber();
        await SaveAsync(ProcessedAt(store, posOrderId));

        DbUpdateException refused = await RefusedAsync(db => db.Orders.Add(ProcessedAt(store, posOrderId)));

        Assert.Equal(2601, Assert.IsType<SqlException>(refused.InnerException).Number);
        Assert.True(refused.IsDuplicateKey());
    }

    [Fact]
    public async Task A_missing_parent_row_is_not_a_duplicate()
    {
        DbUpdateException refused = await RefusedAsync(db => db.OrderVersions.Add(TestRows.NewVersion(orderId: -1)));

        Assert.Equal(547, Assert.IsType<SqlException>(refused.InnerException).Number);
        Assert.False(refused.IsDuplicateKey());
    }

    private static Order ProcessedAt(PosStore store, int posOrderId)
    {
        Order order = TestRows.NewOrder();
        order.PosCustomerId = store.PosCustomerId;
        order.PosStoreId = store.PosStoreId;
        order.PosOrderId = posOrderId;
        return order;
    }

    private async Task<Order> SaveAsync(Order order)
    {
        await using RelayDbContext db = database.NewContext();
        db.Orders.Add(order);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return order;
    }

    private async Task<DbUpdateException> RefusedAsync(Action<RelayDbContext> add)
    {
        await using RelayDbContext db = database.NewContext();
        add(db);
        return await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
    }
}
