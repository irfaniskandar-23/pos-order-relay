using OrderPlane.Functions.Core.Ingest;
using OrderPlane.Functions.Core.Processing;

namespace OrderPlane.Functions.Core.Ports;

/// <summary>
/// One platform's payload knowledge (ADR-0007).
/// </summary>
public interface IPlatformAdapter
{
    /// <summary>
    /// The platform code used in the route, the token and <c>Orders.Platform</c>, such as <c>grab</c>.
    /// </summary>
    string Platform { get; }

    EnvelopeReading ReadEnvelope(string rawBody);

    OrderMapping ToStandardOrder(string rawPayload);
}
