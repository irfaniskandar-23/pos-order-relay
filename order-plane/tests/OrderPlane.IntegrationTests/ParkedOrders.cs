namespace OrderPlane.IntegrationTests;

/// <summary>
/// The sweep releases parked orders of every store, so tests that park orders never run at the same time.
/// <see href="https://xunit.net/docs/running-tests-in-parallel"/>
/// </summary>
public static class ParkedOrders
{
    public const string Name = "Parked orders";
}
