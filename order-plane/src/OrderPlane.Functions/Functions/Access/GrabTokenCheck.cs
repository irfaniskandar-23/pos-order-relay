using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Tokens;

namespace OrderPlane.Functions.Functions.Access;

/// <summary>
/// Checks the token on each Grab webhook call (ADR-0022 §1, "What the webhook checks").
/// </summary>
public sealed class GrabTokenCheck
{
    private const string BearerPrefix = "Bearer ";
    private const string AccessTokenType = "at+jwt";
    private const string GrabPlatform = "grab";
    private const string GrabScope = "food.partner_api";

    private readonly TokenValidationParameters _parameters;

    /// <summary>
    /// Takes only the public key, so this check can never sign a token (ADR-0026).
    /// </summary>
    public GrabTokenCheck(TokenOptions tokenOptions, SecurityKey publicKey)
    {
        _parameters = new TokenValidationParameters
        {
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            IssuerSigningKey = publicKey,
            ValidIssuer = tokenOptions.Issuer,
            ValidAudience = tokenOptions.Audience,
            ValidTypes = [AccessTokenType],
            ClockSkew = TimeSpan.FromMinutes(1),
        };
    }

    public async Task<AccessDecision> CheckAsync(string? authorizationHeader)
    {
        string? token = ReadBearerToken(authorizationHeader);
        if (token is null)
        {
            return AccessDecision.MissingToken;
        }

        JsonWebTokenHandler handler = new();
        TokenValidationResult result = await handler.ValidateTokenAsync(token, _parameters);
        if (!result.IsValid)
        {
            return AccessDecision.InvalidToken;
        }

        var validToken = (JsonWebToken)result.SecurityToken;
        if (!IsForGrab(validToken))
        {
            return AccessDecision.InsufficientScope;
        }

        return AccessDecision.Allowed;
    }

    private static string? ReadBearerToken(string? authorizationHeader)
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

    private static bool IsForGrab(JsonWebToken token)
    {
        token.TryGetPayloadValue(TokenClaims.Platform, out string? platform);
        if (platform != GrabPlatform)
        {
            return false;
        }

        token.TryGetPayloadValue(TokenClaims.Scope, out string? scope);
        if (scope is null)
        {
            return false;
        }

        string[] scopes = scope.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return scopes.Contains(GrabScope);
    }
}
