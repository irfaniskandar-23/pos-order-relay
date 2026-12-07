namespace OrderPlane.Functions.Core.Ingest;

/// <summary>
/// Either the envelope, or why the body can't be read. The problem is logged; the body never is.
/// </summary>
public sealed record EnvelopeReading(
    InboundEnvelope? Envelope,

    string? Problem
)
{
    public static EnvelopeReading Read(InboundEnvelope envelope)
    {
        return new EnvelopeReading(envelope, null);
    }

    public static EnvelopeReading Unreadable(string problem)
    {
        return new EnvelopeReading(null, problem);
    }
}
