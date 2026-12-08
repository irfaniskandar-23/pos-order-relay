namespace OrderPlane.Functions.Core.Ingest;

/// <summary>
/// The order's unique key already exists (ADR-0003 §3).
/// </summary>
public sealed class OrderAlreadyStoredException(Exception innerException)
    : Exception("The order is already stored.", innerException);
