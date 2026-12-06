using System.Buffers.Text;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace OrderPlane.Functions.Tokens;

// Issues Grab's access tokens (ADR-0022 §1). The checks run in the ADR's order, and nothing here touches SQL.
public sealed class TokenService(
    IOptionsMonitor<OAuthClients> clients, IOptions<TokenSettings> settings, ITokenKey key, TimeProvider time)
{
    // Grab marks scope as optional, so a request without one is granted this.
    public const string GrabScope = "food.partner_api";

    public async Task<TokenResult> IssueAsync(TokenRequest request, CancellationToken cancellationToken)
    {
        if (request.GrantType != "client_credentials")
        {
            return new TokenResult.Refused(StatusCodes.Status400BadRequest, "unsupported_grant_type");
        }

        // A wrong ID and a wrong secret get the same answer, so a caller can't tell which half was wrong.
        // An unknown ID is refused from memory, so made-up IDs never reach Key Vault.
        if (request.ClientId is null || request.ClientSecret is null
            || !clients.CurrentValue.TryGetValue(request.ClientId, out OAuthClient? client)
            || !client.SecretMatches(request.ClientSecret))
        {
            return new TokenResult.Refused(StatusCodes.Status401Unauthorized, "invalid_client");
        }

        string[] scopes = string.IsNullOrWhiteSpace(request.Scope)
            ? [GrabScope]
            : request.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (!client.Allows(scopes))
        {
            return new TokenResult.Refused(StatusCodes.Status400BadRequest, "invalid_scope");
        }

        string token = await CreateTokenAsync(request.ClientId, client.Platform, string.Join(' ', scopes), cancellationToken);
        return new TokenResult.Issued(token, (int)settings.Value.Lifetime.TotalSeconds);
    }

    // A JWT in RFC 9068's layout. It's put together here, not by a library, because live the signature comes
    // from Key Vault, and the private key never leaves it.
    private async Task<string> CreateTokenAsync(string clientId, string platform, string scope, CancellationToken cancellationToken)
    {
        DateTimeOffset now = time.GetUtcNow();
        var header = new Header("RS256", "at+jwt", key.KeyId);
        var claims = new Claims(
            settings.Value.Issuer,
            settings.Value.Audience,
            clientId,
            clientId,
            platform,
            scope,
            now.ToUnixTimeSeconds(),
            now.Add(settings.Value.Lifetime).ToUnixTimeSeconds(),
            Guid.NewGuid().ToString());

        string headerAndPayload = Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(header))
            + "." + Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(claims));
        byte[] signature = await key.SignAsync(Encoding.ASCII.GetBytes(headerAndPayload), cancellationToken);
        return headerAndPayload + "." + Base64Url.EncodeToString(signature);
    }

    private sealed record Header(
        [property: JsonPropertyName("alg")] string Algorithm,
        [property: JsonPropertyName("typ")] string Type,
        [property: JsonPropertyName("kid")] string KeyId);

    // It carries no secrets, no store and no personal data: anyone holding the token can read it.
    private sealed record Claims(
        [property: JsonPropertyName("iss")] string Issuer,
        [property: JsonPropertyName("aud")] string Audience,
        [property: JsonPropertyName("sub")] string Subject,
        [property: JsonPropertyName("client_id")] string ClientId,
        [property: JsonPropertyName("platform")] string Platform,
        [property: JsonPropertyName("scope")] string Scope,
        [property: JsonPropertyName("iat")] long IssuedAt,
        [property: JsonPropertyName("exp")] long Expires,
        [property: JsonPropertyName("jti")] string TokenId);
}

// Grab's token request: a JSON body, where standard OAuth servers expect a form (ADR-0022 §1).
public sealed record TokenRequest(
    [property: JsonPropertyName("client_id")] string? ClientId,
    [property: JsonPropertyName("client_secret")] string? ClientSecret,
    [property: JsonPropertyName("grant_type")] string? GrantType,
    [property: JsonPropertyName("scope")] string? Scope);

// What the service decided: a token, or an OAuth error code with its HTTP status.
public abstract record TokenResult
{
    public sealed record Issued(string AccessToken, int ExpiresIn) : TokenResult;

    public sealed record Refused(int StatusCode, string Error) : TokenResult;
}
