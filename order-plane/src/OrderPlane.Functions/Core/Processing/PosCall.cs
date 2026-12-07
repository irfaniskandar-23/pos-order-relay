namespace OrderPlane.Functions.Core.Processing;

/// <summary>
/// Whether a processing run called the POS, and whether it answered (ADR-0003 §7).
/// </summary>
public enum PosCall
{
    NotCalled,
    Answered,
    NoAnswer,
}
