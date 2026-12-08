namespace PosApi;

/// <summary>
/// The headers of the POS API (ADR-0022 §3, ADR-0003 §6).
/// </summary>
public static class PosHeaders
{
    /// <summary>
    /// The POS customer's own key, which says who is calling.
    /// </summary>
    public const string ApiKey = "X-Api-Key";

    public const string IdempotencyKey = "Idempotency-Key";
}