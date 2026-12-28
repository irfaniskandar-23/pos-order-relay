using GrabOrders;

namespace GrabSimulator;

/// <summary>
/// A day's orders for every active merchant, mixed across scenarios (daily orders design).
/// </summary>
public sealed class DailyPlan
{
    public const int OrdersPerMerchant = 100;

    public const int EditedPerMerchant = 5;

    public const int ResentPerMerchant = 5;

    public const int PosErrorsPerDay = 3;

    public const int NotSetUpOnMondays = 3;

    public const string Normal = "normal";

    public const string Edited = "edited";

    public const string Resent = "resent";

    public const string Invalid = "invalid";

    public const string PosError = "pos-error";

    public const string NotSetUp = "not-set-up";

    private const string Completed = "COMPLETED";

    private const string Rejected = "REJECTED";

    private const string Failed = "FAILED";

    private const string RequireSetup = "REQUIRE_SETUP";

    private readonly ScenarioOrders _orders = new([]);

    public IReadOnlyList<DailyOrder> For(IReadOnlyList<DailyMerchant> merchants, DateOnly day)
    {
        List<DailyOrder> planned = [];
        for (int index = 0; index < merchants.Count; index++)
        {
            bool getsPosError = GetsPosError(index, merchants.Count, day);
            AddMerchant(planned, merchants[index], getsPosError);
        }

        if (day.DayOfWeek == DayOfWeek.Monday)
        {
            AddNotSetUp(planned);
        }

        DailyOrder[] mixed = [.. planned];
        Random.Shared.Shuffle(mixed);
        return mixed;
    }

    /// <summary>
    /// The failing merchants move along by one each day, so the same store isn't always red.
    /// </summary>
    private static bool GetsPosError(int merchantIndex, int merchantCount, DateOnly day)
    {
        int first = day.DayNumber % merchantCount;
        int place = (merchantIndex - first + merchantCount) % merchantCount;
        return place < PosErrorsPerDay;
    }

    /// <summary>
    /// Stores take turns, so the two orders that fail land at different stores where there's more than one.
    /// </summary>
    private void AddMerchant(List<DailyOrder> planned, DailyMerchant merchant, bool getsPosError)
    {
        List<string> scenarios = [Invalid];
        if (getsPosError)
        {
            scenarios.Add(PosError);
        }

        scenarios.AddRange(Enumerable.Repeat(Edited, EditedPerMerchant));
        scenarios.AddRange(Enumerable.Repeat(Resent, ResentPerMerchant));
        int normal = OrdersPerMerchant - scenarios.Count;
        scenarios.AddRange(Enumerable.Repeat(Normal, normal));

        for (int index = 0; index < scenarios.Count; index++)
        {
            DemoStore store = merchant.Stores[index % merchant.Stores.Count];
            planned.Add(Plan(scenarios[index], store));
        }
    }

    private void AddNotSetUp(List<DailyOrder> planned)
    {
        for (int number = 1; number <= NotSetUpOnMondays; number++)
        {
            PlannedOrder order = _orders.NewOrder(DemoStores.NotSetUp);
            planned.Add(Ends(NotSetUp, RequireSetup, null, [order]));
        }
    }

    private DailyOrder Plan(string scenario, DemoStore store)
    {
        switch (scenario)
        {
            case Invalid:
                {
                    PlannedOrder order = _orders.Invalid(store);
                    return Ends(scenario, Rejected, null, [order]);
                }

            case PosError:
                {
                    PlannedOrder order = _orders.PosError(store);
                    return Ends(scenario, Failed, null, [order]);
                }

            case Edited:
                return PlanEdited(store);

            case Resent:
                {
                    PlannedOrder order = _orders.NewOrder(store);
                    return Ends(scenario, Completed, 1, [order, order, order]);
                }

            default:
                {
                    PlannedOrder order = _orders.NewOrder(store);
                    return Ends(scenario, Completed, 1, [order]);
                }
        }
    }

    /// <summary>
    /// Edits to 2 and 3, then the first edit arrives late: the POS should hold version 3 (S4).
    /// </summary>
    private DailyOrder PlanEdited(DemoStore store)
    {
        DemoMenuItem menuItem = store.Menu[0];
        SampleItem one = new(menuItem.Code, 1, menuItem.Price, "", false);
        SampleItem two = one with { Quantity = 2 };
        SampleItem three = one with { Quantity = 3 };

        PlannedOrder original = _orders.NewOrder(store, [one]);
        PlannedOrder firstEdit = _orders.Edit(original, [two]);
        PlannedOrder secondEdit = _orders.Edit(original, [three]);
        return Ends(Edited, Completed, 3, [original, firstEdit, secondEdit, firstEdit]);
    }

    private static DailyOrder Ends(string scenario, string status, int? version, IReadOnlyList<PlannedOrder> webhooks)
    {
        string orderId = webhooks[0].Details.OrderId;
        SentDailyOrder expected = new(orderId, scenario, status, version);
        return new DailyOrder(webhooks, expected);
    }
}
