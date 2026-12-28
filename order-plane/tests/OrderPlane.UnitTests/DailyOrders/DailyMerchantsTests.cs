using GrabOrders;
using Xunit;

namespace OrderPlane.UnitTests.DailyOrders;

/// <summary>
/// Who gets daily orders on which day, and that each new merchant has 5 to 10 stores (daily orders design).
/// </summary>
public sealed class DailyMerchantsTests
{
    private static readonly DateOnly _firstDay = new(2027, 1, 4);

    [Theory]
    [InlineData(-1, 3)]
    [InlineData(0, 3)]
    [InlineData(1, 3)]
    [InlineData(2, 4)]
    [InlineData(3, 4)]
    [InlineData(13, 9)]
    [InlineData(14, 10)]
    [InlineData(100, 10)]
    public void A_merchant_joins_every_second_day_up_to_ten(int daysLater, int expected)
    {
        IReadOnlyList<DailyMerchant> active = DailyMerchants.ActiveOn(_firstDay, _firstDay.AddDays(daysLater));

        Assert.Equal(expected, active.Count);
    }

    [Fact]
    public void Every_new_merchant_has_5_to_10_stores()
    {
        IEnumerable<DailyMerchant> added = DailyMerchants.All.Skip(3);

        Assert.All(added, merchant => Assert.InRange(merchant.Stores.Count, 5, 10));
    }

    [Fact]
    public void Every_store_belongs_to_its_merchant_and_has_its_own_ids()
    {
        List<DemoStore> stores = [];
        foreach (DailyMerchant merchant in DailyMerchants.All)
        {
            Assert.All(merchant.Stores, store => Assert.Equal(merchant.PosCustomerId, store.PosCustomerId));
            Assert.All(merchant.Stores, store => Assert.Equal(merchant.Name, store.MerchantName));
            stores.AddRange(merchant.Stores);
        }

        Assert.Equal(stores.Count, stores.DistinctBy(store => store.PlatformStoreId).Count());
        Assert.Equal(stores.Count, stores.DistinctBy(store => store.PosStoreId).Count());
    }
}
