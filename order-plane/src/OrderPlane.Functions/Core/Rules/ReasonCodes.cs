namespace OrderPlane.Functions.Core.Rules;

/// <summary>
/// Why an order isn't completed; the list grows with the code (data model: where rules live).
/// </summary>
public static class ReasonCodes
{
    public const string PosError = "POS_ERROR";

    public const string Timeout = "TIMEOUT";

    public const string RateLimited = "RATE_LIMITED";

    public const string PosKeyRefused = "POS_KEY_REFUSED";

    public const string PosRejected = "POS_REJECTED";

    public const string StoreNotSetUp = "STORE_NOT_SET_UP";

    public const string MappingFailed = "MAPPING_FAILED";

    public const string PosKeyMissing = "POS_KEY_MISSING";

    /// <summary>
    /// The store's breaker is open, so the POS wasn't called (ADR-0003 §7).
    /// </summary>
    public const string PosUnavailable = "POS_UNAVAILABLE";

    /// <summary>
    /// A completed run that found the order already in the POS, after a 409 (data model: ProcessingResults).
    /// </summary>
    public const string AlreadyInPos = "ALREADY_IN_POS";

    /// <summary>
    /// No connection was made, so the POS never saw the order (ADR-0003 §7).
    /// </summary>
    public const string PosUnreachable = "POS_UNREACHABLE";
}
