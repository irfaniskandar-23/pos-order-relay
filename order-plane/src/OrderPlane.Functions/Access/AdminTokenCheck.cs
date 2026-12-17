using System.Security.Claims;
using System.Text;
using AdminApi;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace OrderPlane.Functions.Access;

/// <summary>
/// Checks the Entra token on each admin call (ADR-0022 §4, "What the admin endpoints check").
/// <see href="https://learn.microsoft.com/entra/identity-platform/access-tokens#validate-tokens"/>
/// </summary>
public sealed class AdminTokenCheck
{
    private const string RolesClaim = "roles";
    private const string ObjectIdClaim = "oid";
    private const string LocalIssuer = "local-admin";

    private readonly TokenValidationParameters? _parameters;

    /// <summary>
    /// Null parameters mean the door isn't set up, so it refuses every call.
    /// </summary>
    public AdminTokenCheck(TokenValidationParameters? parameters)
    {
        _parameters = parameters;
    }

    /// <summary>
    /// Our directory's v2.0 tokens, with keys from its metadata, which refreshes when Entra rotates them.
    /// </summary>
    public static TokenValidationParameters ForEntra(string tenantId, string audience, BaseConfigurationManager signingKeys)
    {
        return new TokenValidationParameters
        {
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            ValidIssuer = $"https://login.microsoftonline.com/{tenantId}/v2.0",
            ValidAudience = audience,
            ConfigurationManager = signingKeys,
            ClockSkew = TimeSpan.FromMinutes(1),
        };
    }

    /// <summary>
    /// Entra's metadata document for our directory's v2.0 tokens.
    /// </summary>
    public static ConfigurationManager<OpenIdConnectConfiguration> EntraSigningKeys(string tenantId)
    {
        string metadata = $"https://login.microsoftonline.com/{tenantId}/v2.0/.well-known/openid-configuration";
        return new ConfigurationManager<OpenIdConnectConfiguration>(metadata, new OpenIdConnectConfigurationRetriever(), new HttpDocumentRetriever());
    }

    /// <summary>
    /// Development only: a key the AppHost shares with the portal and the tests, since there's no Entra locally.
    /// </summary>
    public static TokenValidationParameters ForLocal(string audience, string sharedKey)
    {
        byte[] keyBytes = Encoding.UTF8.GetBytes(sharedKey);

        return new TokenValidationParameters
        {
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidIssuer = LocalIssuer,
            ValidAudience = audience,
            IssuerSigningKey = new SymmetricSecurityKey(keyBytes),
            ClockSkew = TimeSpan.FromMinutes(1),
        };
    }

    public async Task<AdminAccess> CheckAsync(string? authorizationHeader)
    {
        string? token = BearerToken.Read(authorizationHeader);
        if (token is null)
        {
            return new AdminAccess(AccessDecision.MissingToken, null);
        }

        if (_parameters is null)
        {
            return new AdminAccess(AccessDecision.InvalidToken, null);
        }

        JsonWebTokenHandler handler = new();
        TokenValidationResult result = await handler.ValidateTokenAsync(token, _parameters);
        if (!result.IsValid)
        {
            return new AdminAccess(AccessDecision.InvalidToken, null);
        }

        string? callerId = result.ClaimsIdentity.FindFirst(ObjectIdClaim)?.Value;
        if (!HasAdminRole(result.ClaimsIdentity))
        {
            return new AdminAccess(AccessDecision.MissingRole, callerId);
        }

        return new AdminAccess(AccessDecision.Allowed, callerId);
    }

    private static bool HasAdminRole(ClaimsIdentity identity)
    {
        return identity.Claims.Any(claim => claim.Type == RolesClaim && claim.Value == AdminRoutes.AdminRole);
    }
}
