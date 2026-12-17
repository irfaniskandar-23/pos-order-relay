namespace OrderPlane.Functions.Access;

/// <summary>
/// Reads the token from an <c>Authorization: Bearer</c> header, for every door.
/// <see href="https://www.rfc-editor.org/rfc/rfc6750#section-2.1"/>
/// </summary>
public static class BearerToken
{
    private const string BearerPrefix = "Bearer ";

    /// <summary>
    /// The token, or null when the header has none.
    /// </summary>
    public static string? Read(string? authorizationHeader)
    {
        if (string.IsNullOrWhiteSpace(authorizationHeader))
        {
            return null;
        }

        if (!authorizationHeader.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string token = authorizationHeader.Substring(BearerPrefix.Length).Trim();
        if (token.Length == 0)
        {
            return null;
        }

        return token;
    }
}
