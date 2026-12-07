using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Tokens;
using Xunit;

namespace OrderPlane.UnitTests.Tokens;

/// <summary>
/// ADR-0022 §1: the four checks, in order, and the token they hand out.
/// </summary>
public sealed class TokenServiceTests : IDisposable
{
    private const string ClientCredentials = "client_credentials";
    private const string ClientId = "simulator";
    private const string Secret = "the-right-secret";
    private const string OldSecret = "the-old-secret";
    private const string Scope = "food.partner_api";
    private const string Issuer = "http://localhost:7071";
    private const string Audience = "order-plane-webhooks";
    private const string KeyId = "test-key";

    private static readonly DateTimeOffset _now = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    private readonly RSA _key = RSA.Create(2048);

    public void Dispose()
    {
        _key.Dispose();
    }

    [Fact]
    public async Task A_good_request_gets_a_signed_token_with_every_claim()
    {
        TokenRequest request = new(ClientCredentials, ClientId, Secret, Scope);

        TokenResult result = Issue(request);

        Assert.Null(result.Error);
        Assert.Equal(3600, result.ExpiresIn);

        TokenValidationResult check = await Check(result.AccessToken!);
        Assert.True(check.IsValid, check.Exception?.Message);

        var token = (JsonWebToken)check.SecurityToken;
        Assert.Equal("RS256", token.Alg);
        Assert.Equal("at+jwt", token.Typ);
        Assert.Equal(KeyId, token.Kid);
        Assert.Equal(Issuer, token.Issuer);
        Assert.Equal([Audience], token.Audiences);
        Assert.Equal(ClientId, token.Subject);
        Assert.Equal(ClientId, token.GetClaim(TokenClaims.ClientId).Value);
        Assert.Equal("grab", token.GetClaim(TokenClaims.Platform).Value);
        Assert.Equal(Scope, token.GetClaim(TokenClaims.Scope).Value);
        Assert.Equal(_now.UtcDateTime, token.IssuedAt);
        Assert.Equal(_now.AddHours(1).UtcDateTime, token.ValidTo);
        Assert.True(Guid.TryParse(token.Id, out _));
    }

    [Fact]
    public void No_scope_is_granted_the_clients_scope()
    {
        TokenRequest request = new(ClientCredentials, ClientId, Secret, Scope: null);

        TokenResult result = Issue(request);

        var token = new JsonWebToken(result.AccessToken!);
        Assert.Equal(Scope, token.GetClaim(TokenClaims.Scope).Value);
    }

    [Fact]
    public void The_previous_secret_still_works_during_a_rotation()
    {
        TokenRequest request = new(ClientCredentials, ClientId, OldSecret, null);
        OAuthClient client = CreateClient();
        client.PreviousSecretHash = HashOf(OldSecret);

        TokenResult result = Issue(request, client);

        Assert.Null(result.Error);
    }

    [Fact]
    public void A_stored_hash_in_upper_case_still_matches()
    {
        TokenRequest request = new(ClientCredentials, ClientId, Secret, null);
        OAuthClient client = CreateClient();
        client.SecretHash = HashOf(Secret).ToUpperInvariant();

        TokenResult result = Issue(request, client);

        Assert.Null(result.Error);
    }

    [Fact]
    public void Another_grant_type_is_refused()
    {
        TokenRequest request = new("password", ClientId, Secret, null);

        TokenResult result = Issue(request);

        Assert.Equal(OAuthErrors.UnsupportedGrantType, result.Error);
    }

    [Fact]
    public void An_unknown_client_is_refused()
    {
        TokenRequest request = new(ClientCredentials, "someone-else", Secret, null);

        TokenResult result = Issue(request);

        Assert.Equal(OAuthErrors.InvalidClient, result.Error);
    }

    [Fact]
    public void A_wrong_secret_gets_the_same_error_as_an_unknown_client()
    {
        TokenRequest request = new(ClientCredentials, ClientId, "a-wrong-secret", null);

        TokenResult result = Issue(request);

        Assert.Equal(OAuthErrors.InvalidClient, result.Error);
    }

    [Fact]
    public void A_scope_the_client_isnt_allowed_is_refused()
    {
        TokenRequest request = new(ClientCredentials, ClientId, Secret, "food.other");

        TokenResult result = Issue(request);

        Assert.Equal(OAuthErrors.InvalidScope, result.Error);
    }

    [Fact]
    public void The_grant_type_is_checked_first()
    {
        TokenRequest request = new("password", "someone-else", "a-wrong-secret", null);

        TokenResult result = Issue(request);

        Assert.Equal(OAuthErrors.UnsupportedGrantType, result.Error);
    }

    private static OAuthClient CreateClient()
    {
        return new OAuthClient
        {
            Platform = "grab",
            SecretHash = HashOf(Secret),
            AllowedScopes = Scope,
        };
    }

    private TokenResult Issue(TokenRequest request)
    {
        OAuthClient client = CreateClient();
        return Issue(request, client);
    }

    private TokenResult Issue(TokenRequest request, OAuthClient client)
    {
        Dictionary<string, OAuthClient> clients = new()
        {
            [ClientId] = client,
        };

        TokenOptions tokenOptions = new()
        {
            Issuer = Issuer,
            Audience = Audience,
        };

        RsaSecurityKey signingKey = new(_key);
        signingKey.KeyId = KeyId;
        SigningCredentials signingCredentials = new(signingKey, SecurityAlgorithms.RsaSha256);

        TokenService service = new(
            Options.Create(tokenOptions),
            new FixedOptionsMonitor<Dictionary<string, OAuthClient>>(clients),
            signingCredentials,
            new FixedTime(_now));

        return service.Issue(request);
    }

    /// <summary>
    /// The webhook's check from ADR-0022 §1, with the algorithm pinned to RS256.
    /// </summary>
    private Task<TokenValidationResult> Check(string token)
    {
        RSAParameters publicHalf = _key.ExportParameters(includePrivateParameters: false);

        TokenValidationParameters parameters = new()
        {
            ValidAlgorithms = ["RS256"],
            IssuerSigningKey = new RsaSecurityKey(publicHalf),
            ValidIssuer = Issuer,
            ValidAudience = Audience,
            ValidTypes = ["at+jwt"],
            ValidateLifetime = false,
        };

        JsonWebTokenHandler handler = new();
        return handler.ValidateTokenAsync(token, parameters);
    }

    private static string HashOf(string secret)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(secret);
        byte[] hash = SHA256.HashData(bytes);
        return Convert.ToHexStringLower(hash);
    }

    private sealed class FixedOptionsMonitor<T>(T value) : IOptionsMonitor<T>
    {
        public T CurrentValue
        {
            get
            {
                return value;
            }
        }

        public T Get(string? name)
        {
            return value;
        }

        public IDisposable? OnChange(Action<T, string?> listener)
        {
            return null;
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }
    }
}
