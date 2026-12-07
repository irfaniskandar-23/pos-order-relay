using Microsoft.AspNetCore.Http;

namespace OrderPlane.Functions.Functions.Access;

/// <summary>
/// Whether a caller may go on, and if not, the reply it gets.
/// <see href="https://www.rfc-editor.org/rfc/rfc6750#section-3.1"/>
/// </summary>
public sealed record AccessDecision(
    bool IsAllowed,

    int StatusCode,

    string? Error
)
{
    public static readonly AccessDecision Allowed = new(true, StatusCodes.Status200OK, null);

    /// <summary>
    /// No token at all: RFC 6750 says to send no error code.
    /// </summary>
    public static readonly AccessDecision MissingToken = new(false, StatusCodes.Status401Unauthorized, null);

    public static readonly AccessDecision InvalidToken = new(false, StatusCodes.Status401Unauthorized, "invalid_token");

    public static readonly AccessDecision InsufficientScope = new(false, StatusCodes.Status403Forbidden, "insufficient_scope");
}
