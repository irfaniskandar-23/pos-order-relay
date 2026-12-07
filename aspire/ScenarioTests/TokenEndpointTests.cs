using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using Aspire.Hosting.Testing;
using Xunit;

/// <summary>
/// Grab asks the running order plane for a token (ADR-0022 §1, Flow C steps 3 to 6).
/// </summary>
public class TokenEndpointTests(RunningSystem system)
{
    [Fact]
    public async Task The_local_client_gets_a_token()
    {
        using HttpResponseMessage response = await AskForToken(system.ClientSecret);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Replies.AssertJson(response);

        TokenResponseDto? answer = await response.Content.ReadFromJsonAsync<TokenResponseDto>(TestContext.Current.CancellationToken);
        Assert.NotNull(answer);
        Assert.Equal("Bearer", answer.TokenType);
        Assert.Equal(3600, answer.ExpiresIn);

        string[] tokenParts = answer.AccessToken.Split('.');
        Assert.Equal(3, tokenParts.Length);
    }

    [Fact]
    public async Task A_wrong_secret_is_refused()
    {
        using HttpResponseMessage response = await AskForToken("not-the-secret");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Replies.AssertJson(response);

        TokenErrorDto? answer = await response.Content.ReadFromJsonAsync<TokenErrorDto>(TestContext.Current.CancellationToken);
        Assert.NotNull(answer);
        Assert.Equal("invalid_client", answer.Error);
    }

    [Fact]
    public async Task A_request_missing_fields_is_refused()
    {
        Dictionary<string, string> emptyBody = new();

        using HttpClient http = system.App.CreateHttpClient("order-plane");
        using HttpResponseMessage response = await http.PostAsJsonAsync("/oauth/token", emptyBody, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Replies.AssertJson(response);

        TokenErrorDto? answer = await response.Content.ReadFromJsonAsync<TokenErrorDto>(TestContext.Current.CancellationToken);
        Assert.NotNull(answer);
        Assert.Equal("invalid_request", answer.Error);
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("null")]
    public async Task A_body_that_isnt_a_token_request_gets_oauths_error(string body)
    {
        StringContent content = new(body, Encoding.UTF8, "application/json");

        using HttpClient http = system.App.CreateHttpClient("order-plane");
        using HttpResponseMessage response = await http.PostAsync("/oauth/token", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Replies.AssertJson(response);

        TokenErrorDto? answer = await response.Content.ReadFromJsonAsync<TokenErrorDto>(TestContext.Current.CancellationToken);
        Assert.NotNull(answer);
        Assert.Equal("invalid_request", answer.Error);
    }

    private async Task<HttpResponseMessage> AskForToken(string secret)
    {
        Dictionary<string, string> body = new()
        {
            ["client_id"] = system.ClientId,
            ["client_secret"] = secret,
            ["grant_type"] = "client_credentials",
            ["scope"] = "food.partner_api",
        };

        using HttpClient http = system.App.CreateHttpClient("order-plane");
        return await http.PostAsJsonAsync("/oauth/token", body, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Read as an outside caller would, so the tests don't reuse the order plane's types.
    /// </summary>
    private sealed record TokenResponseDto(
        [property: JsonPropertyName("access_token")]
        string AccessToken,

        [property: JsonPropertyName("token_type")]
        string TokenType,

        [property: JsonPropertyName("expires_in")]
        int ExpiresIn
    );

    private sealed record TokenErrorDto(
        [property: JsonPropertyName("error")]
        string Error
    );
}
