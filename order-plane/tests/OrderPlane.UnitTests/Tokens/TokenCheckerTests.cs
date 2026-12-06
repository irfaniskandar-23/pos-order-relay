using System.Buffers.Text;
using System.Text;
using OrderPlane.Functions.Tokens;
using Xunit;

namespace OrderPlane.UnitTests.Tokens;

// What the webhook checks, one test per row of ADR-0022 §1's table.
public class TokenCheckerTests
{
    private readonly TokenTestSetup _setup = new();

    [Fact]
    public async Task A_token_from_the_token_endpoint_is_allowed_for_its_platform()
    {
        string token = await IssueAsync(_setup.Service());

        Assert.Equal(TokenCheck.Allowed, await CheckAsync($"Bearer {token}"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Basic Z3JhYjpzZWNyZXQ=")]
    [InlineData("Bearer not-a-token")]
    public async Task No_token_or_not_a_bearer_token_is_unauthorized(string? authorization)
    {
        Assert.Equal(TokenCheck.Unauthorized, await CheckAsync(authorization));
    }

    [Fact]
    public async Task A_token_signed_by_another_key_is_unauthorized()
    {
        var otherSetup = new TokenTestSetup();
        string token = await IssueAsync(otherSetup.Service());

        Assert.Equal(TokenCheck.Unauthorized, await CheckAsync($"Bearer {token}"));
    }

    [Fact]
    public async Task A_token_whose_payload_was_changed_is_unauthorized()
    {
        string[] parts = (await IssueAsync(_setup.Service())).Split('.');
        string payload = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(parts[1])).Replace("\"grab\"", "\"foodpanda\"");
        string tampered = $"{parts[0]}.{Base64Url.EncodeToString(Encoding.UTF8.GetBytes(payload))}.{parts[2]}";

        Assert.Equal(TokenCheck.Unauthorized, await CheckAsync($"Bearer {tampered}"));
    }

    [Fact]
    public async Task An_unsigned_token_is_unauthorized_because_the_algorithm_is_pinned()
    {
        string[] parts = (await IssueAsync(_setup.Service())).Split('.');
        string noneHeader = Base64Url.EncodeToString("""{"alg":"none","typ":"at+jwt"}"""u8);

        Assert.Equal(TokenCheck.Unauthorized, await CheckAsync($"Bearer {noneHeader}.{parts[1]}."));
    }

    [Fact]
    public async Task An_expired_token_is_unauthorized_past_the_one_minute_leeway()
    {
        var twoHoursAgo = new FixedTime(DateTimeOffset.UtcNow.AddHours(-2));
        string token = await IssueAsync(_setup.Service(twoHoursAgo));

        Assert.Equal(TokenCheck.Unauthorized, await CheckAsync($"Bearer {token}"));
    }

    [Theory]
    [InlineData("https://someone-else.example", "order-plane-webhooks")]
    [InlineData("https://order-plane.example", "another-api")]
    public async Task A_token_from_another_issuer_or_for_another_audience_is_unauthorized(string issuer, string audience)
    {
        var settings = new TokenSettings { Issuer = issuer, Audience = audience, Lifetime = TimeSpan.FromHours(1) };
        string token = await IssueAsync(_setup.Service(settings: settings));

        Assert.Equal(TokenCheck.Unauthorized, await CheckAsync($"Bearer {token}"));
    }

    [Fact]
    public async Task A_good_token_on_another_platforms_webhook_is_forbidden()
    {
        string token = await IssueAsync(_setup.Service());

        Assert.Equal(TokenCheck.Forbidden, await CheckAsync($"Bearer {token}", platform: "foodpanda"));
    }

    [Fact]
    public async Task A_good_token_without_Grabs_scope_is_forbidden()
    {
        _setup.Clients[TokenTestSetup.ClientId].AllowedScopes = "food.partner_api reports.read";
        string token = await IssueAsync(_setup.Service(), scope: "reports.read");

        Assert.Equal(TokenCheck.Forbidden, await CheckAsync($"Bearer {token}"));
    }

    private static async Task<string> IssueAsync(TokenService service, string? scope = null)
    {
        TokenResult result = await service.IssueAsync(TokenTestSetup.Request(scope: scope), TestContext.Current.CancellationToken);
        return Assert.IsType<TokenResult.Issued>(result).AccessToken;
    }

    private Task<TokenCheck> CheckAsync(string? authorization, string platform = "grab") =>
        _setup.Checker().CheckAsync(authorization, platform, TestContext.Current.CancellationToken);
}
