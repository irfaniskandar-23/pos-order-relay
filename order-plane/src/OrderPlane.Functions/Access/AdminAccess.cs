namespace OrderPlane.Functions.Access;

/// <summary>
/// The admin door's answer, and who called when it let them in.
/// </summary>
public sealed record AdminAccess(
    AccessDecision Decision,

    string? CallerId
);
