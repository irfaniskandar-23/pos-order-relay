using Microsoft.IdentityModel.JsonWebTokens;
using OrderPlane.Functions.Tokens;
using Xunit;

namespace OrderPlane.UnitTests.Tokens;

// The token endpoint's checks and answers, one test per row of ADR-0022 §1.
public class TokenServiceTests
{
    private readonly TokenTestSetup _setup = new();

    [Fact]
    public async Task A_known_client_gets_a_one_hour_token_with_the_RFC_9068_claims()
    {
        TokenResult result = await _setup.Service().IssueAsync(TokenTestSetup.Request(), TestContext.Current.CancellationToken);

        TokenResult.Issued issued = Assert.IsType<TokenResult.Issued>(result);
        Assert.Equal(3600, issued.ExpiresIn);
        var token = new JsonWebToken(issued.AccessToken);
        Assert.Equal("RS256", token.Alg);
        Assert.Equal("at+jwt", token.Typ);
        Assert.Equal("local", token.Kid);
        Assert.Equal(TokenTestSetup.Settings.Issuer, token.Issuer);
        Assert.Equal([TokenTestSetup.Settings.Audience], token.Audiences);
        Assert.Equal(TokenTestSetup.ClientId, token.Subject);
        Assert.Equal(TokenTestSetup.ClientId, token.GetClaim("client_id").Value);
        Assert.Equal("grab", token.GetClaim("platform").Value);
        Assert.Equal(TokenService.GrabScope, token.GetClaim("scope").Value);
        Assert.Equal(TimeSpan.FromHours(1), token.ValidTo - token.IssuedAt);
        Assert.False(string.IsNullOrEmpty(token.Id));
    }

    [Fact]
    public async Task A_grant_type_other_than_client_credentials_is_unsupported_grant_type()
    {
        TokenResult result = await _setup.Service().IssueAsync(TokenTestSetup.Request(grantType: "password"), TestContext.Current.CancellationToken);

        Assert.Equal(new TokenResult.Refused(400, "unsupported_grant_type"), result);
    }

    [Fact]
    public async Task An_unknown_client_is_invalid_client()
    {
        TokenResult result = await _setup.Service().IssueAsync(TokenTestSetup.Request(clientId: "made-up"), TestContext.Current.CancellationToken);

        Assert.Equal(new TokenResult.Refused(401, "invalid_client"), result);
    }

    [Theory]
    [InlineData("wrong-secret-wrong-secret-wrong-s")]
    [InlineData(null)]
    public async Task A_wrong_or_missing_secret_is_invalid_client_like_an_unknown_client(string? secret)
    {
        TokenResult result = await _setup.Service().IssueAsync(TokenTestSetup.Request(secret: secret), TestContext.Current.CancellationToken);

        Assert.Equal(new TokenResult.Refused(401, "invalid_client"), result);
    }

    [Fact]
    public async Task During_a_rotation_the_previous_secret_still_works()
    {
        _setup.Clients[TokenTestSetup.ClientId].SecretHash = TokenTestSetup.Hash("the-new-secret-the-new-secret-12");
        _setup.Clients[TokenTestSetup.ClientId].PreviousSecretHash = TokenTestSetup.Hash(TokenTestSetup.OldSecret);

        TokenResult result = await _setup.Service().IssueAsync(TokenTestSetup.Request(secret: TokenTestSetup.OldSecret), TestContext.Current.CancellationToken);

        Assert.IsType<TokenResult.Issued>(result);
    }

    [Fact]
    public async Task A_scope_the_client_isnt_allowed_is_invalid_scope()
    {
        TokenResult result = await _setup.Service().IssueAsync(TokenTestSetup.Request(scope: "food.partner_api admin"), TestContext.Current.CancellationToken);

        Assert.Equal(new TokenResult.Refused(400, "invalid_scope"), result);
    }

    [Fact]
    public async Task A_request_without_a_scope_is_granted_Grabs_scope()
    {
        TokenResult result = await _setup.Service().IssueAsync(TokenTestSetup.Request(scope: null), TestContext.Current.CancellationToken);

        var token = new JsonWebToken(Assert.IsType<TokenResult.Issued>(result).AccessToken);
        Assert.Equal(TokenService.GrabScope, token.GetClaim("scope").Value);
    }
}
