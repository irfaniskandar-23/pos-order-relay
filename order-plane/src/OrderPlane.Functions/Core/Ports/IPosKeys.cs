namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// Each POS customer's key (ADR-0022 §3). Returns <c>null</c> when the customer has none.
/// </summary>
public interface IPosKeys
{
    string? Find(int posCustomerId);
}
