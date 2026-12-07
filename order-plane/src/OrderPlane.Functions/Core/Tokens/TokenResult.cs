namespace OrderPlane.Functions.Core.Tokens;

/// <summary>
/// Either a token and its lifetime in seconds, or an OAuth error code.
/// </summary>
public sealed record TokenResult(
    string? AccessToken,

    int ExpiresIn,

    string? Error
)
{
    public static TokenResult Issued(string accessToken, int expiresIn)
    {
        return new TokenResult(accessToken, expiresIn, null);
    }

    public static TokenResult Refused(string error)
    {
        return new TokenResult(null, 0, error);
    }
}

/// <summary>
/// <see href="https://www.rfc-editor.org/rfc/rfc6749#section-5.2"/>
/// </summary>
public static class OAuthErrors
{
    public const string InvalidRequest = "invalid_request";

    public const string UnsupportedGrantType = "unsupported_grant_type";

    public const string InvalidClient = "invalid_client";

    public const string InvalidScope = "invalid_scope";
}
