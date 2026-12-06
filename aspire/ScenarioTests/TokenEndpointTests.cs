using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Aspire.Hosting.Testing;
using Xunit;

// The running order plane's token endpoint, called the way Grab calls it (ADR-0022 §1).
public class TokenEndpointTests(RunningSystem system)
{
    [Fact(Timeout = 600_000)]
    public async Task The_simulator_gets_a_one_hour_bearer_token_that_isnt_cached()
    {
        using HttpClient http = system.App.CreateHttpClient("order-plane");

        HttpResponseMessage response = await http.PostAsJsonAsync(
            "/oauth/token", new { client_id = "simulator", client_secret = system.SimulatorSecret, grant_type = "client_credentials" },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        TokenAnswer? answer = await response.Content.ReadFromJsonAsync<TokenAnswer>(TestContext.Current.CancellationToken);
        Assert.Equal("Bearer", answer?.TokenType);
        Assert.Equal(3600, answer?.ExpiresIn);
        Assert.Equal(3, answer?.AccessToken.Split('.').Length);
    }

    [Fact(Timeout = 600_000)]
    public async Task A_wrong_secret_gets_invalid_client()
    {
        using HttpClient http = system.App.CreateHttpClient("order-plane");

        HttpResponseMessage response = await http.PostAsJsonAsync(
            "/oauth/token", new { client_id = "simulator", client_secret = "wrong", grant_type = "client_credentials" },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid_client", (await response.Content.ReadFromJsonAsync<ErrorAnswer>(TestContext.Current.CancellationToken))?.Error);
    }

    private sealed record TokenAnswer(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("token_type")] string TokenType,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);

    private sealed record ErrorAnswer([property: JsonPropertyName("error")] string Error);
}
