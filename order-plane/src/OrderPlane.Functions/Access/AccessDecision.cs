using Microsoft.AspNetCore.Http;

namespace OrderPlane.Functions.Access;

/// <summary>
/// Whether a caller may go on, and if not, the reply and <c>WWW-Authenticate</c> challenge it gets.
/// <see href="https://www.rfc-editor.org/rfc/rfc6750#section-3"/>
/// </summary>
public sealed record AccessDecision(
    bool IsAllowed,

    int StatusCode,

    string? Error,

    string? Challenge
)
{
    public static readonly AccessDecision Allowed = new(true, StatusCodes.Status200OK, null, null);

    /// <summary>
    /// No token at all: RFC 6750 says to send no error code.
    /// </summary>
    public static readonly AccessDecision MissingToken = new(false, StatusCodes.Status401Unauthorized, null, "Bearer");

    public static readonly AccessDecision InvalidToken = new(false, StatusCodes.Status401Unauthorized, "invalid_token", "Bearer error=\"invalid_token\"");

    /// <summary>
    /// Names the scope the webhook needs, so the caller knows what to ask for.
    /// </summary>
    public static readonly AccessDecision InsufficientScope = new(false, StatusCodes.Status403Forbidden, "insufficient_scope", "Bearer error=\"insufficient_scope\", scope=\"food.partner_api\"");

    /// <summary>
    /// A valid token for the admin API, but without the <c>Orders.Admin</c> role (ADR-0022 §4).
    /// </summary>
    public static readonly AccessDecision MissingRole = new(false, StatusCodes.Status403Forbidden, "insufficient_scope", "Bearer error=\"insufficient_scope\"");
}
