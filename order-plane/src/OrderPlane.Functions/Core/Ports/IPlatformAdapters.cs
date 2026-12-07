namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// The adapter registry, keyed by platform code (ADR-0007).
/// </summary>
public interface IPlatformAdapters
{
    /// <summary>
    /// Returns <c>null</c> for a platform with no adapter.
    /// </summary>
    IPlatformAdapter? Find(string platform);
}
