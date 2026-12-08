namespace OrderPlane.Functions.Core.Rules;

/// <summary>
/// The status a POS answer leads to, and whether it counts as one of the order's attempts (ADR-0003 §7).
/// </summary>
public sealed record Decision(
    OrderStatus Status,

    string? ReasonCode,

    bool UsesAttempt
);
