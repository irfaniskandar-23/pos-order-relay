namespace OrderPlane.Functions.Core.Tokens;

/// <summary>
/// The claims in our access tokens (ADR-0022 §1), shared by the token service and the token check.
/// <see href="https://www.rfc-editor.org/rfc/rfc9068#section-2.2"/>
/// </summary>
public static class TokenClaims
{
    public const string Subject = "sub";

    public const string ClientId = "client_id";

    public const string Platform = "platform";

    public const string Scope = "scope";

    public const string TokenId = "jti";
}
