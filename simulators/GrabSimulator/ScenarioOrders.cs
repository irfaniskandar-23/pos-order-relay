using System.Globalization;
using GrabOrders;

namespace GrabSimulator;

/// <summary>
/// Makes each scenario's Grab orders, with made-up Malaysian customers; from Kopi Kita's menu unless a store is given.
/// </summary>
public sealed class ScenarioOrders(IReadOnlyList<string> stores)
{
    /// <summary>
    /// The mock POS always fails this item, so the order ends <c>FAILED</c> (M1.9 design).
    /// </summary>
    public const string PosErrorItem = "ZZERR1";

    private const int PosErrorPrice = 500;

    /// <summary>
    /// Letters and digits that can't be misread on a slide: no I or O.
    /// </summary>
    private const string IdCharacters = "ABCDEFGHJKLMNPQRSTUVWXYZ0123456789";

    private static readonly string[] _customers = ["Nur Aina", "Tan Wei Ming", "Priya Nair", "Hafiz Ismail", "Lim Mei Ling", "Arjun Pillai", "Chong Li Xuan", "Farah Azmi"];

    private static readonly string[] _notes = ["", "kurang manis, less sweet", "ais sikit, less ice", "tapau, takeaway"];

    private readonly Random _random = Random.Shared;

    /// <summary>
    /// One to three different items from the menu, so each POS line has its own code.
    /// </summary>
    public PlannedOrder NewOrder()
    {
        List<SampleItem> items = ItemsFrom(DemoStores.KopiKitaBangsar.Menu);
        return NewOrder(items);
    }

    public PlannedOrder NewOrder(DemoStore store)
    {
        List<SampleItem> items = ItemsFrom(store.Menu);
        return NewOrder(store, items);
    }

    public PlannedOrder NewOrder(IReadOnlyList<SampleItem> items)
    {
        string storeId = Pick(stores);
        return NewOrder(storeId, items);
    }

    public PlannedOrder NewOrder(DemoStore store, IReadOnlyList<SampleItem> items)
    {
        return NewOrder(store.PlatformStoreId, items);
    }

    private PlannedOrder NewOrder(string storeId, IReadOnlyList<SampleItem> items)
    {
        string orderId = NewOrderId();
        string shortNumber = string.Create(CultureInfo.InvariantCulture, $"GF-{_random.Next(100, 1000)}");
        string customer = Pick(_customers);
        string phone = string.Create(CultureInfo.InvariantCulture, $"601{_random.Next(10_000_000, 100_000_000)}");

        GrabOrderDetails details = new(orderId, storeId, shortNumber, DateTimeOffset.UtcNow, customer, phone, false, items);
        return Plan(details);
    }

    /// <summary>
    /// Grab sends an edit as the whole latest order, with the same ID and order time.
    /// </summary>
    public PlannedOrder Edit(PlannedOrder order, IReadOnlyList<SampleItem> items)
    {
        GrabOrderDetails details = order.Details with
        {
            IsEdit = true,
            Items = items,
        };

        return Plan(details);
    }

    /// <summary>
    /// An add-on the processor can't map, so the order never goes to the POS (M1.10 design).
    /// </summary>
    public PlannedOrder Invalid()
    {
        SampleItem tea = GrabOrderSamples.Tea(1);
        SampleItem teaWithAddOn = tea with { HasAddOn = true };
        return NewOrder([teaWithAddOn]);
    }

    public PlannedOrder Invalid(DemoStore store)
    {
        DemoMenuItem menuItem = store.Menu[0];
        SampleItem withAddOn = new(menuItem.Code, 1, menuItem.Price, "", true);
        return NewOrder(store, [withAddOn]);
    }

    public PlannedOrder PosError()
    {
        return NewOrder([FailingItem()]);
    }

    public PlannedOrder PosError(DemoStore store)
    {
        return NewOrder(store, [FailingItem()]);
    }

    private static SampleItem FailingItem()
    {
        return new SampleItem(PosErrorItem, 1, PosErrorPrice, "", false);
    }

    private List<SampleItem> ItemsFrom(IReadOnlyList<DemoMenuItem> choices)
    {
        int count = _random.Next(1, 4);
        DemoMenuItem[] menu = [.. choices];
        _random.Shuffle(menu);
        return menu
            .Take(count)
            .Select(ToItem)
            .ToList();
    }

    private static PlannedOrder Plan(GrabOrderDetails details)
    {
        string body = GrabOrderSamples.Order(details);
        return new PlannedOrder(details, body);
    }

    private SampleItem ToItem(DemoMenuItem item)
    {
        int quantity = _random.Next(1, 3);
        string note = Pick(_notes);
        return new SampleItem(item.Code, quantity, item.Price, note, false);
    }

    /// <summary>
    /// Shaped like Grab's order IDs, and random so no two runs meet the same order.
    /// </summary>
    private string NewOrderId()
    {
        char[] code = _random.GetItems(IdCharacters.AsSpan(), 10);
        int number = _random.Next(100_000_000, 1_000_000_000);
        return string.Create(CultureInfo.InvariantCulture, $"{number}-C{new string(code)}");
    }

    private T Pick<T>(IReadOnlyList<T> choices)
    {
        int index = _random.Next(choices.Count);
        return choices[index];
    }
}
