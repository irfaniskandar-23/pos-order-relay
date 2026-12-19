using System.Security.Claims;
using System.Text;
using AdminApi;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace GrabSimulator;

/// <summary>
/// Signs the admin token Entra would issue, with the AppHost's local key; trusted in Development only (M4 design).
/// </summary>
public static class LocalAdminToken
{
    private const string Issuer = "local-admin";

    private const string RolesClaim = "roles";

    public static string Create(string sharedKey, string audience)
    {
        byte[] keyBytes = Encoding.UTF8.GetBytes(sharedKey);
        SymmetricSecurityKey key = new(keyBytes);
        DateTime expires = DateTime.UtcNow.AddMinutes(10);
        Claim role = new(RolesClaim, AdminRoutes.AdminRole);

        SecurityTokenDescriptor descriptor = new()
        {
            Issuer = Issuer,
            Audience = audience,
            Expires = expires,
            Subject = new ClaimsIdentity([role]),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        };

        JsonWebTokenHandler handler = new();
        return handler.CreateToken(descriptor);
    }
}
