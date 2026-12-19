namespace GrabOrders;

/// <summary>
/// Three merchants and five stores with fixed IDs, so a regenerate replaces the same stores (M5 design).
/// </summary>
public static class DemoStores
{
    private static readonly DemoMenuItem[] _kopiKitaMenu =
    [
        new("BV001", 450),
        new("BV002", 380),
        new("FD010", 550),
        new("FD011", 480),
    ];

    private static readonly DemoMenuItem[] _nasiLemakMenu =
    [
        new("FD001", 650),
        new("FD002", 1290),
        new("FD003", 1450),
        new("BV001", 450),
    ];

    private static readonly DemoMenuItem[] _rotiMenu =
    [
        new("FD020", 180),
        new("FD021", 300),
        new("FD022", 900),
        new("BV003", 500),
    ];

    /// <summary>
    /// The live demo store, kept as the first store so its setup and POS key carry over.
    /// </summary>
    public static readonly DemoStore KopiKitaBangsar = new("1-CYNGRUNGSBCCC", 1042, "Kopi Kita", Guid.Parse("b1d5c0de-1042-4a11-9d0e-000000000001"), "Kopi Kita Bangsar", _kopiKitaMenu);

    public static readonly DemoStore KopiKitaMidValley = new("1-KKMIDVALLEY01", 1042, "Kopi Kita", Guid.Parse("b1d5c0de-1042-4a11-9d0e-000000000002"), "Kopi Kita Mid Valley", _kopiKitaMenu);

    public static readonly DemoStore NasiLemakShahAlam = new("1-NLBSHAHALAM01", 1043, "Nasi Lemak Bonda", Guid.Parse("b1d5c0de-1043-4a11-9d0e-000000000001"), "Nasi Lemak Bonda Shah Alam", _nasiLemakMenu);

    public static readonly DemoStore NasiLemakSubang = new("1-NLBSUBANGJY01", 1043, "Nasi Lemak Bonda", Guid.Parse("b1d5c0de-1043-4a11-9d0e-000000000002"), "Nasi Lemak Bonda Subang", _nasiLemakMenu);

    public static readonly DemoStore RotiCornerPetalingJaya = new("1-ROTICORNERPJ1", 1044, "Roti Corner", Guid.Parse("b1d5c0de-1044-4a11-9d0e-000000000001"), "Roti Corner Petaling Jaya", _rotiMenu);

    /// <summary>
    /// A Grab store that sends orders before anyone has set it up.
    /// </summary>
    public static readonly DemoStore NotSetUp = new("1-NEWSTORENOSET", null, null, null, null, _rotiMenu);

    public static readonly IReadOnlyList<DemoStore> SetUp = [KopiKitaBangsar, KopiKitaMidValley, NasiLemakShahAlam, NasiLemakSubang, RotiCornerPetalingJaya];

    public static readonly IReadOnlyList<DemoStore> All = [.. SetUp, NotSetUp];
}
