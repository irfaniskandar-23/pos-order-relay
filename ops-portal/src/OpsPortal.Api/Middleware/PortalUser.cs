using System.Security.Claims;

namespace OpsPortal.Api.Middleware;

/// <summary>The signed-in person as a plain value, so services never read headers or claims (ADR-0027).</summary>
public sealed record PortalUser(
    string UserId,

    string Role,

    string? Name
)
{
    /// <summary>The person, or null when the sign-in carried no user ID.</summary>
    public static PortalUser? From(ClaimsPrincipal principal)
    {
        string? userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId is null)
        {
            return null;
        }

        string role = PortalRoles.Reviewer;
        if (principal.IsInRole(PortalRoles.Admin))
        {
            role = PortalRoles.Admin;
        }

        string? name = principal.FindFirstValue(ClaimTypes.Name);
        return new PortalUser(userId, role, name);
    }
}
