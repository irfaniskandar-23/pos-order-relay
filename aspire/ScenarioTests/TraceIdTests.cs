using System.Net;
using System.Net.Http.Json;
using System.Text;
using Aspire.Hosting.Testing;
using Xunit;

/// <summary>
/// Every reply from the order plane carries its trace ID, refusals included (ADR-0009, decision 3).
/// </summary>
public class TraceIdTests(RunningSystem system)
{
    private const string HeaderName = "Trace-Id";
    private const int TraceIdLength = 32;

    [Fact]
    public async Task A_token_reply_carries_the_trace_id()
    {
        Dictionary<string, string> body = new()
        {
            ["client_id"] = system.ClientId,
            ["client_secret"] = system.ClientSecret,
            ["grant_type"] = "client_credentials",
            ["scope"] = "food.partner_api",
        };

        using HttpClient http = system.App.CreateHttpClient("order-plane");
        using HttpResponseMessage response = await http.PostAsJsonAsync("/oauth/token", body, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertTraceId(response);
    }

    [Fact]
    public async Task A_webhook_without_a_token_carries_the_trace_id()
    {
        StringContent content = new("{}", Encoding.UTF8, "application/json");

        using HttpClient http = system.App.CreateHttpClient("order-plane");
        using HttpResponseMessage response = await http.PostAsync("/webhooks/grab/orders", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        AssertTraceId(response);
    }

    [Fact]
    public async Task A_body_that_isnt_json_carries_the_trace_id()
    {
        StringContent content = new("{not json", Encoding.UTF8, "application/json");

        using HttpClient http = system.App.CreateHttpClient("order-plane");
        using HttpResponseMessage response = await http.PostAsync("/oauth/token", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertTraceId(response);
    }

    private static void AssertTraceId(HttpResponseMessage response)
    {
        bool found = response.Headers.TryGetValues(HeaderName, out IEnumerable<string>? values);
        Assert.True(found, $"The reply has no {HeaderName} header.");

        string traceId = Assert.Single(values!);
        Assert.Equal(TraceIdLength, traceId.Length);
        Assert.True(traceId.All(Uri.IsHexDigit), $"'{traceId}' isn't a hex trace ID.");
    }
}
