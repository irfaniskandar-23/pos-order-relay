using GrabOrders;
using GrabSimulator;
using Xunit;

namespace OrderPlane.UnitTests.DailyOrders;

/// <summary>
/// Each day's mix of scenarios, and that planned failures stay under the alert limits (daily orders design).
/// </summary>
public sealed class DailyPlanTests
{
    private static readonly DateOnly _monday = new(2027, 1, 4);

    private static readonly DateOnly _tuesday = new(2027, 1, 5);

    /// <summary>
    /// The live daily check's failure-rate threshold (infra/main.bicep).
    /// </summary>
    private const double AlertThreshold = 0.15;

    private readonly DailyPlan _plan = new();

    [Fact]
    public void Every_merchant_gets_100_orders_with_every_scenario()
    {
        IReadOnlyList<DailyOrder> orders = _plan.For(DailyMerchants.All, _tuesday);

        foreach (DailyMerchant merchant in DailyMerchants.All)
        {
            List<DailyOrder> own = OrdersOf(orders, merchant);
            Assert.Equal(DailyPlan.OrdersPerMerchant, own.Count);
            Assert.Equal(DailyPlan.EditedPerMerchant, Count(own, DailyPlan.Edited));
            Assert.Equal(DailyPlan.ResentPerMerchant, Count(own, DailyPlan.Resent));
            Assert.Equal(1, Count(own, DailyPlan.Invalid));
        }

        Assert.Equal(DailyPlan.PosErrorsPerDay, Count(orders, DailyPlan.PosError));
        Assert.Equal(orders.Count, orders.DistinctBy(order => order.Expected.OrderId).Count());
    }

    [Fact]
    public void Only_mondays_have_orders_from_a_store_nobody_set_up()
    {
        Assert.Equal(DailyPlan.NotSetUpOnMondays, Count(_plan.For(DailyMerchants.All, _monday), DailyPlan.NotSetUp));
        Assert.Equal(0, Count(_plan.For(DailyMerchants.All, _tuesday), DailyPlan.NotSetUp));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(10)]
    public void No_store_fails_enough_planned_orders_to_raise_the_daily_alert(int merchantCount)
    {
        var merchants = DailyMerchants.All
            .Take(merchantCount)
            .ToList();

        for (int day = 0; day < merchantCount; day++)
        {
            IReadOnlyList<DailyOrder> orders = _plan.For(merchants, _tuesday.AddDays(day));
            IEnumerable<IGrouping<string, DailyOrder>> stores = orders
                .Where(order => order.Expected.Scenario != DailyPlan.NotSetUp)
                .GroupBy(order => order.Webhooks[0].Details.StoreId);

            foreach (IGrouping<string, DailyOrder> store in stores)
            {
                int failing = store.Count(order => order.Expected.ExpectedStatus != "COMPLETED");
                double rate = (double)failing / store.Count();
                Assert.True(rate <= AlertThreshold, $"{store.Key} fails {rate:P0} on day {day}.");
            }
        }
    }

    [Fact]
    public void An_edited_order_ends_with_its_older_edit_arriving_late()
    {
        IReadOnlyList<DailyOrder> orders = _plan.For(DailyMerchants.All, _tuesday);
        DailyOrder edited = orders.First(order => order.Expected.Scenario == DailyPlan.Edited);

        int[] quantities = [.. edited.Webhooks.Select(webhook => webhook.Details.Items[0].Quantity)];

        Assert.Equal([1, 2, 3, 2], quantities);
        Assert.Equal(edited.Webhooks[1].Body, edited.Webhooks[3].Body);
        Assert.Equal(3, edited.Expected.ExpectedVersion);
    }

    private static List<DailyOrder> OrdersOf(IReadOnlyList<DailyOrder> orders, DailyMerchant merchant)
    {
        var storeIds = merchant.Stores
            .Select(store => store.PlatformStoreId)
            .ToHashSet();
        return orders
            .Where(order => storeIds.Contains(order.Webhooks[0].Details.StoreId))
            .ToList();
    }

    private static int Count(IReadOnlyList<DailyOrder> orders, string scenario)
    {
        return orders.Count(order => order.Expected.Scenario == scenario);
    }
}
