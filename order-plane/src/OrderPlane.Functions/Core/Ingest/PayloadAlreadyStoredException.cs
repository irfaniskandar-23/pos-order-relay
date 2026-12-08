namespace OrderPlane.Functions.Core.Ingest;

/// <summary>
/// The order already has this exact payload: a repeated or older edit (ADR-0003 §3).
/// </summary>
public sealed class PayloadAlreadyStoredException(Exception innerException)
    : Exception("The order already has this payload.", innerException);
