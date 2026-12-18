namespace AdminApi;

/// <summary>
/// The admin door's path and role, the same on both sides (ADR-0022 §4).
/// </summary>
public static class AdminRoutes
{
    public const string Rerun = "ops/orders/rerun";

    /// <summary>
    /// The warm-up before a demo: answers once the relay database does (ADR-0008).
    /// </summary>
    public const string Ready = "health/ready";

    public const string AdminRole = "Orders.Admin";

    /// <summary>
    /// A day of demo orders fits in one batch (M4 design).
    /// </summary>
    public const int RerunBatchLimit = 100;
}
