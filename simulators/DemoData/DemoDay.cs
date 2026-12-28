using System.Globalization;
using GrabOrders;

namespace DemoData;

/// <summary>
/// Plans a day of orders at the demo stores, busiest at lunch and dinner (M5 design).
/// </summary>
public static class DemoDay
{
    public const int IncidentOrders = 7;

    public const int RejectedOrders = 2;

    public const int WaitingForSetupOrders = 3;

    public const int RetryingOrders = 2;

    public const int StuckOrders = 1;

    private const string UnknownItem = "ZZBAD1";

    private const int UnknownItemPrice = 990;

    private const int FirstPosOrderId = 1_000_000_000;

    private const int PosOrderIdsPerDay = 1_000;

    private static readonly TimeSpan _malaysia = TimeSpan.FromHours(8);

    private static readonly TimeSpan _opening = TimeSpan.FromHours(8);

    private static readonly TimeSpan _lateClosing = TimeSpan.FromHours(22);

    private static readonly TimeSpan _firstAllowedNow = TimeSpan.FromHours(9);

    private static readonly TimeSpan _incidentStart = new(12, 10, 0);

    private static readonly TimeSpan _incidentLength = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan _stuckAge = TimeSpan.FromHours(2);

    /// <summary>Orders per hour from 08:00 to 21:00, peaking at lunch and dinner.</summary>
    private static readonly int[] _ordersPerHour = [2, 3, 3, 4, 9, 9, 4, 3, 3, 5, 9, 9, 5, 3];

    private static readonly string[] _firstNames = ["Aisyah", "Farid", "Mei Ling", "Arjun", "Nurul", "Hafiz", "Siew Lan", "Kavitha", "Danial", "Wei Jie", "Syafiqah", "Ravi"];

    private static readonly string[] _notes = ["", "", "", "Less sugar", "No ice", "Extra spicy", "Sambal on the side"];

    public static DateOnly MalaysianDay(DateTimeOffset now)
    {
        DateTimeOffset local = now.ToOffset(_malaysia);
        return DateOnly.FromDateTime(local.DateTime);
    }

    /// <summary>
    /// The day to seed: today from 08:00 until now, or all of yesterday before 09:00.
    /// </summary>
    public static DemoDayWindow WindowFor(DateTimeOffset now)
    {
        DateTimeOffset local = now.ToOffset(_malaysia);
        DateOnly today = MalaysianDay(now);

        if (local.TimeOfDay < _firstAllowedNow)
        {
            DateOnly yesterday = today.AddDays(-1);
            return Window(yesterday, LocalTime(yesterday, _lateClosing), false);
        }

        return Window(today, now.ToUniversalTime(), true);
    }

    /// <summary>
    /// Every order of the day, the same list for the same day and time.
    /// </summary>
    public static IReadOnlyList<DemoOrder> Plan(DemoDayWindow window)
    {
        Random random = new(window.Day.DayNumber);
        List<DemoOrder> orders = [];

        AddUsualOrders(orders, window, random);
        AddIncident(orders, window, random);
        AddRejected(orders, window, random);
        AddWaitingForSetup(orders, window, random);

        if (window.IsToday)
        {
            AddRetrying(orders, window, random);
            AddStuck(orders, window, random);
        }

        var byTime = orders
            .OrderBy(order => order.ReceivedAt)
            .ToList();

        return Number(byTime, window.Day);
    }

    private static DemoDayWindow Window(DateOnly day, DateTimeOffset closesAt, bool isToday)
    {
        DateTimeOffset dayStart = LocalTime(day, TimeSpan.Zero);
        DateTimeOffset dayEnd = LocalTime(day.AddDays(1), TimeSpan.Zero);
        DateTimeOffset opensAt = LocalTime(day, _opening);

        return new DemoDayWindow(day, dayStart, dayEnd, opensAt, closesAt, isToday);
    }

    private static DateTimeOffset LocalTime(DateOnly day, TimeSpan timeOfDay)
    {
        var localMidnight = day.ToDateTime(TimeOnly.MinValue);
        DateTimeOffset local = new DateTimeOffset(localMidnight, _malaysia).Add(timeOfDay);
        return local.ToUniversalTime();
    }

    private static void AddUsualOrders(List<DemoOrder> orders, DemoDayWindow window, Random random)
    {
        for (int hour = 0; hour < _ordersPerHour.Length; hour++)
        {
            DateTimeOffset hourStart = window.OpensAt.AddHours(hour);

            for (int index = 0; index < _ordersPerHour[hour]; index++)
            {
                DateTimeOffset receivedAt = hourStart.AddSeconds(random.Next(3600));

                if (receivedAt >= window.ClosesAt.AddMinutes(-1))
                {
                    continue;
                }

                DemoStore store = DemoStores.SetUp[random.Next(DemoStores.SetUp.Count)];
                bool isEdited = random.Next(10) == 0;
                orders.Add(Order(store, receivedAt, DemoOutcome.InPos, isEdited, MenuItems(store, random), random));
            }
        }
    }

    /// <summary>
    /// The lunchtime burst of POS errors at one store, or the half hour just gone if lunch hasn't come yet (DEMO-3).
    /// </summary>
    private static void AddIncident(List<DemoOrder> orders, DemoDayWindow window, Random random)
    {
        DateTimeOffset start = window.OpensAt.Add(_incidentStart - _opening);
        DateTimeOffset latestStart = window.ClosesAt.Add(-_incidentLength).AddMinutes(-30);

        if (start > latestStart)
        {
            start = latestStart;
        }

        if (start < window.OpensAt)
        {
            start = window.OpensAt;
        }

        int spacing = (int)_incidentLength.TotalSeconds / IncidentOrders;

        for (int index = 0; index < IncidentOrders; index++)
        {
            DateTimeOffset receivedAt = start.AddSeconds((index * spacing) + random.Next(spacing / 2));
            DemoStore store = DemoStores.KopiKitaBangsar;
            orders.Add(Order(store, receivedAt, DemoOutcome.Failed, false, MenuItems(store, random), random));
        }
    }

    private static void AddRejected(List<DemoOrder> orders, DemoDayWindow window, Random random)
    {
        DemoStore store = DemoStores.NasiLemakSubang;

        for (int index = 0; index < RejectedOrders; index++)
        {
            List<SampleItem> items = MenuItems(store, random);
            items.Add(new SampleItem(UnknownItem, 1, UnknownItemPrice, "", false));
            orders.Add(Order(store, AnyTime(window, random), DemoOutcome.Rejected, false, items, random));
        }
    }

    private static void AddWaitingForSetup(List<DemoOrder> orders, DemoDayWindow window, Random random)
    {
        DemoStore store = DemoStores.NotSetUp;

        for (int index = 0; index < WaitingForSetupOrders; index++)
        {
            orders.Add(Order(store, AnyTime(window, random), DemoOutcome.WaitingForSetup, false, MenuItems(store, random), random));
        }
    }

    private static void AddRetrying(List<DemoOrder> orders, DemoDayWindow window, Random random)
    {
        DemoStore store = DemoStores.KopiKitaMidValley;

        for (int index = 0; index < RetryingOrders; index++)
        {
            DateTimeOffset receivedAt = window.ClosesAt.AddMinutes(-10).AddSeconds(random.Next(480));
            orders.Add(Order(store, receivedAt, DemoOutcome.Retrying, false, MenuItems(store, random), random));
        }
    }

    private static void AddStuck(List<DemoOrder> orders, DemoDayWindow window, Random random)
    {
        DemoStore store = DemoStores.RotiCornerPetalingJaya;
        DateTimeOffset receivedAt = window.ClosesAt.Add(-_stuckAge);

        if (receivedAt < window.OpensAt)
        {
            receivedAt = window.OpensAt;
        }

        orders.Add(Order(store, receivedAt, DemoOutcome.Stuck, false, MenuItems(store, random), random));
    }

    private static DateTimeOffset AnyTime(DemoDayWindow window, Random random)
    {
        TimeSpan open = window.ClosesAt.AddMinutes(-15) - window.OpensAt;
        int seconds = random.Next((int)open.TotalSeconds);
        return window.OpensAt.AddSeconds(seconds);
    }

    private static List<SampleItem> MenuItems(DemoStore store, Random random)
    {
        int count = random.Next(1, 4);
        List<SampleItem> items = [];

        for (int index = 0; index < count; index++)
        {
            DemoMenuItem item = store.Menu[random.Next(store.Menu.Count)];
            int quantity = random.Next(1, 3);
            string note = _notes[random.Next(_notes.Length)];
            items.Add(new SampleItem(item.Code, quantity, item.Price, note, false));
        }

        return items;
    }

    private static DemoOrder Order(DemoStore store, DateTimeOffset receivedAt, DemoOutcome outcome, bool isEdited, IReadOnlyList<SampleItem> items, Random random)
    {
        string name = _firstNames[random.Next(_firstNames.Length)];
        string phone = string.Create(CultureInfo.InvariantCulture, $"601{random.Next(10_000_000, 99_999_999)}");
        DateTimeOffset second = TrimToSecond(receivedAt);

        return new DemoOrder(store, "", "", second, outcome, isEdited, items, name, phone, 0);
    }

    private static DateTimeOffset TrimToSecond(DateTimeOffset time)
    {
        long ticks = time.UtcTicks - (time.UtcTicks % TimeSpan.TicksPerSecond);
        return new DateTimeOffset(ticks, TimeSpan.Zero);
    }

    /// <summary>
    /// Gives each order IDs unique to its day, so a regenerate never meets another day's orders.
    /// </summary>
    private static List<DemoOrder> Number(List<DemoOrder> orders, DateOnly day)
    {
        string dayCode = day.ToString("yyMMdd", CultureInfo.InvariantCulture);
        int firstPosOrderId = FirstPosOrderId + ((day.DayNumber % 1_000_000) * PosOrderIdsPerDay);
        List<DemoOrder> numbered = [];

        for (int index = 0; index < orders.Count; index++)
        {
            int number = index + 1;
            string platformOrderId = string.Create(CultureInfo.InvariantCulture, $"{dayCode}-DEMO{number:D4}");
            string shortNumber = string.Create(CultureInfo.InvariantCulture, $"GF-{number:D3}");
            DemoOrder order = orders[index] with
            {
                PlatformOrderId = platformOrderId,
                ShortOrderNumber = shortNumber,
                PosOrderId = firstPosOrderId + number,
            };
            numbered.Add(order);
        }

        return numbered;
    }
}
