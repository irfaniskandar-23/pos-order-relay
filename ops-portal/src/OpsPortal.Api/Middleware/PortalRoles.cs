namespace OpsPortal.Api.Middleware;

/// <summary>The portal's roles, and the policy every <c>/api</c> route needs (ADR-0023 §2).</summary>
public static class PortalRoles
{
    public const string Admin = "Admin";

    public const string Reviewer = "Reviewer";

    public const string PolicyName = "PortalUser";
}
