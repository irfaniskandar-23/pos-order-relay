namespace AdminApi;

/// <summary>
/// The order plane's two answers; the portal adds <see cref="Failed"/> when the call itself fails (data model, AuditEntries).
/// </summary>
public static class RerunOutcomes
{
    public const string Queued = "QUEUED";

    public const string Skipped = "SKIPPED";

    public const string Failed = "FAILED";
}
