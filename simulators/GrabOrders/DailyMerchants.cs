using System.Globalization;

namespace GrabOrders;

/// <summary>
/// The merchants that get daily orders, in the order they join (daily orders design).
/// </summary>
public static class DailyMerchants
{
    private const int ActiveFromTheStart = 3;

    private const int DaysBetweenMerchants = 2;

    private static readonly DemoMenuItem[] _grillMenu =
    [
        new("FD030", 1200),
        new("FD031", 1500),
        new("FD032", 350),
        new("BV001", 450),
    ];

    private static readonly DemoMenuItem[] _noodleMenu =
    [
        new("FD040", 850),
        new("FD041", 950),
        new("FD042", 1100),
        new("BV002", 380),
    ];

    private static readonly DemoMenuItem[] _dessertMenu =
    [
        new("DS001", 550),
        new("DS002", 650),
        new("DS003", 300),
        new("BV003", 500),
    ];

    /// <summary>
    /// Each customer number needs a POS key and a mock POS setting before it joins (ADR-0022 §3).
    /// </summary>
    public static readonly IReadOnlyList<DailyMerchant> All =
    [
        new(1042, "Kopi Kita", [DemoStores.KopiKitaBangsar, DemoStores.KopiKitaMidValley]),
        new(1043, "Nasi Lemak Bonda", [DemoStores.NasiLemakShahAlam, DemoStores.NasiLemakSubang]),
        new(1044, "Roti Corner", [DemoStores.RotiCornerPetalingJaya]),
        Merchant(1045, "Satay Kampung Kita", "SATAYKITA", _grillMenu, ["Kajang", "Bangi", "Cheras", "Ampang", "Gombak"]),
        Merchant(1046, "Mee Goreng Utara", "MEEUTARA", _noodleMenu, ["Alor Setar", "Sungai Petani", "Butterworth", "Bayan Lepas", "Taiping", "Ipoh"]),
        Merchant(1047, "Ayam Percik Timur", "AYAMTIMUR", _grillMenu, ["Kota Bharu", "Pasir Mas", "Kuala Terengganu", "Dungun", "Kemaman", "Kuantan", "Temerloh"]),
        Merchant(1048, "Cendol Seri Manis", "CENDOLSERI", _dessertMenu, ["Melaka Raya", "Ayer Keroh", "Alor Gajah", "Jasin", "Muar", "Batu Pahat", "Kluang", "Segamat"]),
        Merchant(1049, "Laksa Selatan", "LAKSASEL", _noodleMenu, ["Johor Bahru", "Skudai", "Masai", "Pasir Gudang", "Kulai", "Senai", "Pontian", "Kota Tinggi", "Mersing"]),
        Merchant(1050, "Kuih Petang", "KUIHPETANG", _dessertMenu, ["Seremban", "Nilai", "Port Dickson", "Putrajaya", "Cyberjaya", "Puchong", "Klang", "Rawang", "Kepong", "Setapak"]),
        Merchant(1051, "Mee Kolok Borneo", "MEEBORNEO", _noodleMenu, ["Kuching", "Sibu", "Miri", "Kota Kinabalu", "Sandakan"]),
    ];

    /// <summary>
    /// Three merchants on the first day, then one more every second day until all have joined.
    /// </summary>
    public static IReadOnlyList<DailyMerchant> ActiveOn(DateOnly firstDay, DateOnly today)
    {
        int daysSinceFirst = Math.Max(0, today.DayNumber - firstDay.DayNumber);
        int joined = daysSinceFirst / DaysBetweenMerchants;
        int active = ActiveFromTheStart + joined;

        return All
            .Take(active)
            .ToList();
    }

    private static DailyMerchant Merchant(int posCustomerId, string name, string storeCode, IReadOnlyList<DemoMenuItem> menu, string[] towns)
    {
        List<DemoStore> stores = [];
        for (int index = 0; index < towns.Length; index++)
        {
            int number = index + 1;
            string platformStoreId = string.Create(CultureInfo.InvariantCulture, $"1-{storeCode}{number:D2}");
            string posStoreId = string.Create(CultureInfo.InvariantCulture, $"b1d5c0de-{posCustomerId}-4a11-9d0e-{number:D12}");
            stores.Add(new DemoStore(platformStoreId, posCustomerId, name, Guid.Parse(posStoreId), $"{name} {towns[index]}", menu));
        }

        return new DailyMerchant(posCustomerId, name, stores);
    }
}
