using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OrderPlane.Functions.Config;

namespace OrderPlane.Functions.Core.Tokens;

/// <summary>
/// Runs ADR-0022 §1's four checks, in order, then issues an RFC 9068 token. Never touches SQL.
/// The clients are read on each request, so a secret rotation applies after the next configuration reload.
/// </summary>
public sealed class TokenService(
    IOptions<TokenOptions> tokenOptions,
    IOptionsMonitor<Dictionary<string, OAuthClient>> clients,
    SigningCredentials signingCredentials,
    TimeProvider time)
{
    private const string ClientCredentials = "client_credentials";
    private const string AccessTokenType = "at+jwt";

    /// <summary>
    /// Stops the handler adding <c>nbf</c>, which ADR-0022 §1's claims don't list.
    /// </summary>
    private static readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };

    public TokenResult Issue(TokenRequest request)
    {
        if (request.GrantType != ClientCredentials)
        {
            return TokenResult.Refused(OAuthErrors.UnsupportedGrantType);
        }

        OAuthClient? client = FindClient(request.ClientId);
        if (client is null)
        {
            return TokenResult.Refused(OAuthErrors.InvalidClient);
        }

        if (!SecretMatches(request.ClientSecret, client))
        {
            return TokenResult.Refused(OAuthErrors.InvalidClient);
        }

        string[] grantedScopes = GrantScopes(request.Scope, client);
        if (grantedScopes.Length == 0)
        {
            return TokenResult.Refused(OAuthErrors.InvalidScope);
        }

        string token = WriteToken(request.ClientId, client, grantedScopes);
        int lifetimeInSeconds = (int)tokenOptions.Value.Lifetime.TotalSeconds;
        return TokenResult.Issued(token, lifetimeInSeconds);
    }

    private OAuthClient? FindClient(string clientId)
    {
        clients.CurrentValue.TryGetValue(clientId, out OAuthClient? client);
        return client;
    }

    /// <summary>
    /// Compares hashes in constant time, so the time a refusal takes says nothing about the secret.
    /// </summary>
    private static bool SecretMatches(string secret, OAuthClient client)
    {
        byte[] secretBytes = Encoding.UTF8.GetBytes(secret);
        byte[] hash = SHA256.HashData(secretBytes);
        if (HashEquals(hash, client.SecretHash))
        {
            return true;
        }

        return HashEquals(hash, client.PreviousSecretHash);
    }

    private static bool HashEquals(byte[] hash, string? storedHex)
    {
        if (string.IsNullOrEmpty(storedHex))
        {
            return false;
        }

        byte[] storedHash = Convert.FromHexString(storedHex);
        return CryptographicOperations.FixedTimeEquals(hash, storedHash);
    }

    /// <summary>
    /// A missing scope gets everything the client is allowed. Asking for anything else grants nothing.
    /// </summary>
    private static string[] GrantScopes(string? requestedScope, OAuthClient client)
    {
        string[] allowed = SplitScopes(client.AllowedScopes);
        if (string.IsNullOrWhiteSpace(requestedScope))
        {
            return allowed;
        }

        string[] requested = SplitScopes(requestedScope);
        bool everyScopeAllowed = requested.All(scope => allowed.Contains(scope));
        if (!everyScopeAllowed)
        {
            return [];
        }

        return requested;
    }

    private string WriteToken(string clientId, OAuthClient client, string[] scopes)
    {
        TokenOptions options = tokenOptions.Value;
        DateTime now = time.GetUtcNow().UtcDateTime;

        SecurityTokenDescriptor descriptor = new()
        {
            TokenType = AccessTokenType,
            Issuer = options.Issuer,
            Audience = options.Audience,
            IssuedAt = now,
            Expires = now.Add(options.Lifetime),
            SigningCredentials = signingCredentials,
            Claims = new Dictionary<string, object>
            {
                [TokenClaims.Subject] = clientId,
                [TokenClaims.ClientId] = clientId,
                [TokenClaims.Platform] = client.Platform,
                [TokenClaims.Scope] = string.Join(' ', scopes),
                [TokenClaims.TokenId] = Guid.NewGuid().ToString(),
            },
        };

        return _handler.CreateToken(descriptor);
    }

    private static string[] SplitScopes(string scopes)
    {
        return scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
