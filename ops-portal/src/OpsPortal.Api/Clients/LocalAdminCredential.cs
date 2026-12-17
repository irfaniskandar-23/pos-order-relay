using System.Security.Claims;
using System.Text;
using AdminApi;
using Azure.Core;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace OpsPortal.Api.Clients;

/// <summary>Development only: signs the token Entra would issue, with the AppHost's shared key (M4 design).</summary>
public sealed class LocalAdminCredential(string sharedKey, string audience) : TokenCredential
{
    private const string LocalIssuer = "local-admin";
    private const string RolesClaim = "roles";

    public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
    {
        byte[] keyBytes = Encoding.UTF8.GetBytes(sharedKey);
        SymmetricSecurityKey key = new(keyBytes);
        DateTimeOffset expiresOn = DateTimeOffset.UtcNow.AddMinutes(10);

        SecurityTokenDescriptor descriptor = new()
        {
            Issuer = LocalIssuer,
            Audience = audience,
            Expires = expiresOn.UtcDateTime,
            Subject = new ClaimsIdentity([new Claim(RolesClaim, AdminRoutes.AdminRole)]),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        };

        string token = new JsonWebTokenHandler().CreateToken(descriptor);
        return new AccessToken(token, expiresOn);
    }

    public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
    {
        AccessToken token = GetToken(requestContext, cancellationToken);
        return ValueTask.FromResult(token);
    }
}
