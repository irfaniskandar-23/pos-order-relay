namespace OrderPlane.Functions.Core.Tokens;

/// <summary>
/// What a client asks for. <see cref="Scope"/> is optional in Grab's contract.
/// </summary>
public sealed record TokenRequest(
    string GrantType,

    string ClientId,

    string ClientSecret,

    string? Scope
);
