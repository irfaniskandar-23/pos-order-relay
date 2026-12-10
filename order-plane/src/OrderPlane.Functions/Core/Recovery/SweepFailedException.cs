namespace OrderPlane.Functions.Core.Recovery;

/// <summary>
/// Thrown so the queue trigger retries the sweep request, and parks it after the last try (M2 design).
/// </summary>
public sealed class SweepFailedException(string message) : Exception(message);
