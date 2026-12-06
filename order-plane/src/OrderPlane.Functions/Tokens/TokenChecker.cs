using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace OrderPlane.Functions.Tokens;

// What the webhook checks before it reads an order (ADR-0022 §1): a bad token is 401, and a good token for
// the wrong platform or without Grab's scope is 403.
public sealed class TokenChecker(IOptions<TokenSettings> settings, ITokenKey key)
{
    private const string BearerPrefix = "Bearer ";
    private static readonly JsonWebTokenHandler _handler = new();

    public async Task<TokenCheck> CheckAsync(string? authorization, string platform, CancellationToken cancellationToken)
    {
        if (authorization is null || !authorization.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return TokenCheck.Unauthorized;
        }

        var parameters = new TokenValidationParameters
        {
            ValidIssuer = settings.Value.Issuer,
            ValidAudience = settings.Value.Audience,
            IssuerSigningKeys = await key.GetCheckingKeysAsync(cancellationToken),
            // Pinned, so the token's own header can't choose the algorithm.
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            ValidTypes = ["at+jwt"],
            ClockSkew = TimeSpan.FromMinutes(1),
        };
        TokenValidationResult result = await _handler.ValidateTokenAsync(authorization[BearerPrefix.Length..].Trim(), parameters);
        if (!result.IsValid)
        {
            return TokenCheck.Unauthorized;
        }

        bool rightPlatform = result.Claims.TryGetValue("platform", out object? claimed) && Equals(claimed, platform);
        bool grabScope = result.Claims.TryGetValue("scope", out object? scope)
            && scope is string scopes
            && scopes.Split(' ').Contains(TokenService.GrabScope, StringComparer.Ordinal);
        return rightPlatform && grabScope ? TokenCheck.Allowed : TokenCheck.Forbidden;
    }
}

public enum TokenCheck
{
    Allowed,
    // 401: no token, or one that's forged, expired or meant for someone else.
    Unauthorized,
    // 403 insufficient_scope: a good token, for the wrong platform or without the scope.
    Forbidden,
}
