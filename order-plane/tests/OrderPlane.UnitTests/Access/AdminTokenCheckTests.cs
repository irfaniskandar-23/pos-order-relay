using System.Security.Claims;
using System.Security.Cryptography;
using AdminApi;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using OrderPlane.Functions.Access;
using Xunit;

namespace OrderPlane.UnitTests.Access;

/// <summary>
/// ADR-0022 §4, "What the admin endpoints check": each row's failure, and a good token passing.
/// </summary>
public sealed class AdminTokenCheckTests : IDisposable
{
    private const string TenantId = "11111111-2222-3333-4444-555555555555";
    private const string OtherTenantId = "99999999-2222-3333-4444-555555555555";
    private const string Audience = "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee";
    private const string CallerId = "0f0f0f0f-1111-2222-3333-444444444444";

    private readonly RSA _key = RSA.Create(2048);
    private readonly RSA _otherKey = RSA.Create(2048);

    public void Dispose()
    {
        _key.Dispose();
        _otherKey.Dispose();
    }

    [Fact]
    public async Task A_good_token_with_the_role_is_allowed_and_names_its_caller()
    {
        string token = WriteToken(new TokenParts());

        AdminAccess access = await Check($"Bearer {token}");

        Assert.Equal(AccessDecision.Allowed, access.Decision);
        Assert.Equal(CallerId, access.CallerId);
    }

    [Fact]
    public async Task No_header_is_refused_without_an_error_code()
    {
        AdminAccess access = await Check(null);

        Assert.Equal(AccessDecision.MissingToken, access.Decision);
    }

    [Fact]
    public async Task A_token_signed_by_another_key_is_refused()
    {
        string token = WriteToken(new TokenParts { SigningKey = _otherKey });

        AdminAccess access = await Check($"Bearer {token}");

        Assert.Equal(AccessDecision.InvalidToken, access.Decision);
    }

    [Fact]
    public async Task A_token_from_another_directory_is_refused()
    {
        string token = WriteToken(new TokenParts { Issuer = IssuerOf(OtherTenantId) });

        AdminAccess access = await Check($"Bearer {token}");

        Assert.Equal(AccessDecision.InvalidToken, access.Decision);
    }

    [Fact]
    public async Task A_token_for_another_api_is_refused()
    {
        string token = WriteToken(new TokenParts { Audience = "another-api" });

        AdminAccess access = await Check($"Bearer {token}");

        Assert.Equal(AccessDecision.InvalidToken, access.Decision);
    }

    [Fact]
    public async Task An_expired_token_is_refused()
    {
        string token = WriteToken(new TokenParts { Expires = DateTime.UtcNow.AddMinutes(-5) });

        AdminAccess access = await Check($"Bearer {token}");

        Assert.Equal(AccessDecision.InvalidToken, access.Decision);
    }

    [Fact]
    public async Task A_good_token_without_the_role_is_forbidden()
    {
        string token = WriteToken(new TokenParts { Roles = ["Orders.Read"] });

        AdminAccess access = await Check($"Bearer {token}");

        Assert.Equal(AccessDecision.MissingRole, access.Decision);
    }

    [Fact]
    public async Task A_door_that_isnt_set_up_refuses_every_token()
    {
        string token = WriteToken(new TokenParts());
        AdminTokenCheck check = new(null);

        AdminAccess access = await check.CheckAsync($"Bearer {token}");

        Assert.Equal(AccessDecision.InvalidToken, access.Decision);
    }

    [Fact]
    public async Task The_local_key_lets_in_a_token_it_signed()
    {
        const string SharedKey = "local-only-admin-key-for-tests-0123456789";
        AdminTokenCheck check = new(AdminTokenCheck.ForLocal(Audience, SharedKey));
        SymmetricSecurityKey key = new(System.Text.Encoding.UTF8.GetBytes(SharedKey));
        SecurityTokenDescriptor descriptor = new()
        {
            Issuer = "local-admin",
            Audience = Audience,
            Expires = DateTime.UtcNow.AddMinutes(10),
            Subject = new ClaimsIdentity([new Claim("roles", AdminRoutes.AdminRole)]),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        };
        string token = new JsonWebTokenHandler().CreateToken(descriptor);

        AdminAccess access = await check.CheckAsync($"Bearer {token}");

        Assert.Equal(AccessDecision.Allowed, access.Decision);
    }

    private static string IssuerOf(string tenantId)
    {
        return $"https://login.microsoftonline.com/{tenantId}/v2.0";
    }

    private async Task<AdminAccess> Check(string? header)
    {
        OpenIdConnectConfiguration metadata = new() { Issuer = IssuerOf(TenantId) };
        metadata.SigningKeys.Add(new RsaSecurityKey(_key.ExportParameters(false)) { KeyId = "entra-key" });
        StaticConfigurationManager<OpenIdConnectConfiguration> signingKeys = new(metadata);

        AdminTokenCheck check = new(AdminTokenCheck.ForEntra(TenantId, Audience, signingKeys));
        return await check.CheckAsync(header);
    }

    private string WriteToken(TokenParts parts)
    {
        RSA signingKey = parts.SigningKey ?? _key;
        RsaSecurityKey key = new(signingKey) { KeyId = "entra-key" };
        List<Claim> claims = [new Claim("oid", CallerId)];
        foreach (string role in parts.Roles)
        {
            claims.Add(new Claim("roles", role));
        }

        SecurityTokenDescriptor descriptor = new()
        {
            Issuer = parts.Issuer ?? IssuerOf(TenantId),
            Audience = parts.Audience,
            NotBefore = parts.Expires.AddHours(-1),
            Expires = parts.Expires,
            Subject = new ClaimsIdentity(claims),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    private sealed class TokenParts
    {
        public RSA? SigningKey { get; init; }

        public string? Issuer { get; init; }

        public string Audience { get; init; } = AdminTokenCheckTests.Audience;

        public DateTime Expires { get; init; } = DateTime.UtcNow.AddMinutes(30);

        public string[] Roles { get; init; } = [AdminRoutes.AdminRole];
    }
}
