using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Aspire.Hosting.Testing;
using Xunit;

/// <summary>
/// The door refuses a request without a JSON body before any function runs (ADR-0022 §7).
/// </summary>
public class RequestShapeTests(RunningSystem system)
{
    private const string TokenPath = "/oauth/token";
    private const string Json = "application/json";

    /// <summary>
    /// The door's reply type. The token function's own refusals are plain JSON, so this tells the two apart.
    /// </summary>
    private const string ProblemJson = "application/problem+json";

    [Fact]
    public async Task Text_that_isnt_json_is_refused()
    {
        StringContent content = new(TokenRequestJson(), Encoding.UTF8, "text/plain");

        using HttpResponseMessage response = await Post(content);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Replies.AssertJson(response);
    }

    [Fact]
    public async Task A_body_without_a_content_type_is_refused()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(TokenRequestJson());
        ByteArrayContent content = new(bytes);

        using HttpResponseMessage response = await Post(content);

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Replies.AssertJson(response);
    }

    [Fact]
    public async Task An_empty_post_is_refused()
    {
        using HttpResponseMessage response = await Post(null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ProblemJson, response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Json_with_a_charset_gets_through()
    {
        StringContent content = new(TokenRequestJson(), Encoding.UTF8, Json);

        using HttpResponseMessage response = await Post(content);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Json_in_mixed_case_gets_through()
    {
        StringContent content = new(TokenRequestJson(), Encoding.UTF8);
        content.Headers.ContentType = new MediaTypeHeaderValue("Application/JSON");

        using HttpResponseMessage response = await Post(content);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_chunked_json_body_gets_through()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(TokenRequestJson());
        StreamContent content = new(new MemoryStream(bytes));
        content.Headers.ContentType = new MediaTypeHeaderValue(Json);

        using HttpRequestMessage request = new(HttpMethod.Post, TokenPath);
        request.Content = content;
        request.Headers.TransferEncodingChunked = true;

        using HttpClient http = system.App.CreateHttpClient("order-plane");
        using HttpResponseMessage response = await http.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<HttpResponseMessage> Post(HttpContent? content)
    {
        using HttpClient http = system.App.CreateHttpClient("order-plane");
        return await http.PostAsync(TokenPath, content, TestContext.Current.CancellationToken);
    }

    private string TokenRequestJson()
    {
        Dictionary<string, string> body = new()
        {
            ["client_id"] = system.ClientId,
            ["client_secret"] = system.ClientSecret,
            ["grant_type"] = "client_credentials",
            ["scope"] = "food.partner_api",
        };

        return JsonSerializer.Serialize(body);
    }
}
