using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Tokens;
using OrderPlane.Functions.Functions.Access;
using Xunit;

namespace OrderPlane.UnitTests.Access;

/// <summary>
/// ADR-0022 §1, "What the webhook checks": each row's failure, and a good token passing.
/// </summary>
public sealed class GrabTokenCheckTests : IDisposable
{
    private const string Issuer = "http://localhost:7071";
    private const string Audience = "order-plane-webhooks";
    private const string GrabScope = "food.partner_api";

    private readonly RSA _key = RSA.Create(2048);
    private readonly RSA _otherKey = RSA.Create(2048);

    public void Dispose()
    {
        _key.Dispose();
        _otherKey.Dispose();
    }

    [Fact]
    public async Task A_good_token_is_allowed()
    {
        string token = WriteToken(new TokenParts());

        AccessDecision decision = await Check($"Bearer {token}");

        Assert.Equal(AccessDecision.Allowed, decision);
    }

    [Fact]
    public async Task No_header_is_refused_without_an_error_code()
    {
        AccessDecision decision = await Check(null);

        Assert.Equal(AccessDecision.MissingToken, decision);
    }

    [Fact]
    public async Task A_header_that_isnt_bearer_is_refused()
    {
        AccessDecision decision = await Check("Basic dXNlcjpwYXNz");

        Assert.Equal(AccessDecision.MissingToken, decision);
    }

    [Fact]
    public async Task Text_that_isnt_a_token_is_refused()
    {
        AccessDecision decision = await Check("Bearer not-a-token");

        Assert.Equal(AccessDecision.InvalidToken, decision);
    }

    [Fact]
    public async Task A_token_signed_with_another_key_is_refused()
    {
        string token = WriteToken(new TokenParts { SigningKey = _otherKey });

        AccessDecision decision = await Check($"Bearer {token}");

        Assert.Equal(AccessDecision.InvalidToken, decision);
    }

    [Fact]
    public async Task A_token_signed_with_a_shared_secret_is_refused()
    {
        byte[] secret = RandomNumberGenerator.GetBytes(32);
        SymmetricSecurityKey sharedKey = new(secret);
        SigningCredentials hmac = new(sharedKey, SecurityAlgorithms.HmacSha256);

        string token = WriteToken(new TokenParts { Credentials = hmac });

        AccessDecision decision = await Check($"Bearer {token}");

        Assert.Equal(AccessDecision.InvalidToken, decision);
    }

    [Fact]
    public async Task An_expired_token_is_refused()
    {
        DateTime twoHoursAgo = DateTime.UtcNow.AddHours(-2);
        string token = WriteToken(new TokenParts { IssuedAt = twoHoursAgo });

        AccessDecision decision = await Check($"Bearer {token}");

        Assert.Equal(AccessDecision.InvalidToken, decision);
    }

    [Fact]
    public async Task A_token_from_another_issuer_is_refused()
    {
        string token = WriteToken(new TokenParts { Issuer = "https://someone-else.example" });

        AccessDecision decision = await Check($"Bearer {token}");

        Assert.Equal(AccessDecision.InvalidToken, decision);
    }

    [Fact]
    public async Task A_token_for_another_audience_is_refused()
    {
        string token = WriteToken(new TokenParts { Audience = "another-api" });

        AccessDecision decision = await Check($"Bearer {token}");

        Assert.Equal(AccessDecision.InvalidToken, decision);
    }

    [Fact]
    public async Task A_token_that_isnt_an_access_token_is_refused()
    {
        string token = WriteToken(new TokenParts { TokenType = "JWT" });

        AccessDecision decision = await Check($"Bearer {token}");

        Assert.Equal(AccessDecision.InvalidToken, decision);
    }

    [Fact]
    public async Task A_token_for_another_platform_is_forbidden()
    {
        string token = WriteToken(new TokenParts { Platform = "foodpanda" });

        AccessDecision decision = await Check($"Bearer {token}");

        Assert.Equal(AccessDecision.InsufficientScope, decision);
    }

    [Fact]
    public async Task A_token_without_grabs_scope_is_forbidden()
    {
        string token = WriteToken(new TokenParts { Scope = "food.other" });

        AccessDecision decision = await Check($"Bearer {token}");

        Assert.Equal(AccessDecision.InsufficientScope, decision);
    }

    [Fact]
    public async Task Grabs_scope_among_others_is_allowed()
    {
        string token = WriteToken(new TokenParts { Scope = $"food.other {GrabScope}" });

        AccessDecision decision = await Check($"Bearer {token}");

        Assert.Equal(AccessDecision.Allowed, decision);
    }

    private Task<AccessDecision> Check(string? authorizationHeader)
    {
        TokenOptions options = new()
        {
            Issuer = Issuer,
            Audience = Audience,
        };

        RSAParameters publicHalf = _key.ExportParameters(includePrivateParameters: false);
        RsaSecurityKey publicKey = new(publicHalf);

        GrabTokenCheck check = new(options, publicKey);
        return check.CheckAsync(authorizationHeader);
    }

    private string WriteToken(TokenParts parts)
    {
        SigningCredentials? credentials = parts.Credentials;
        if (credentials is null)
        {
            RSA signingKey = parts.SigningKey ?? _key;
            credentials = new SigningCredentials(new RsaSecurityKey(signingKey), SecurityAlgorithms.RsaSha256);
        }

        SecurityTokenDescriptor descriptor = new()
        {
            TokenType = parts.TokenType,
            Issuer = parts.Issuer,
            Audience = parts.Audience,
            IssuedAt = parts.IssuedAt,
            NotBefore = parts.IssuedAt,
            Expires = parts.IssuedAt.AddHours(1),
            SigningCredentials = credentials,
            Claims = new Dictionary<string, object>
            {
                [TokenClaims.Platform] = parts.Platform,
                [TokenClaims.Scope] = parts.Scope,
            },
        };

        JsonWebTokenHandler handler = new();
        return handler.CreateToken(descriptor);
    }

    /// <summary>
    /// A good token's parts. Each test changes one.
    /// </summary>
    private sealed class TokenParts
    {
        public string TokenType { get; init; } = "at+jwt";

        public string Issuer { get; init; } = GrabTokenCheckTests.Issuer;

        public string Audience { get; init; } = GrabTokenCheckTests.Audience;

        public DateTime IssuedAt { get; init; } = DateTime.UtcNow;

        public string Platform { get; init; } = "grab";

        public string Scope { get; init; } = GrabScope;

        public RSA? SigningKey { get; init; }

        public SigningCredentials? Credentials { get; init; }
    }
}
