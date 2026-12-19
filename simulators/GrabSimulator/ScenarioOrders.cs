using System.Globalization;
using GrabOrders;

namespace GrabSimulator;

/// <summary>
/// Makes each scenario's Grab orders from Kopi Kita's menu, with made-up Malaysian customers.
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
        int count = _random.Next(1, 4);
        DemoMenuItem[] menu = [.. DemoStores.KopiKitaBangsar.Menu];
        _random.Shuffle(menu);
        var items = menu
            .Take(count)
            .Select(ToItem)
            .ToList();

        return NewOrder(items);
    }

    public PlannedOrder NewOrder(IReadOnlyList<SampleItem> items)
    {
        string orderId = NewOrderId();
        string storeId = Pick(stores);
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

    public PlannedOrder PosError()
    {
        SampleItem item = new(PosErrorItem, 1, PosErrorPrice, "", false);
        return NewOrder([item]);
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
