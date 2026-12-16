using System.Net;
using System.Text.Json;
using Xunit;

namespace OpsPortal.ApiTests;

/// <summary>
/// Every response carries its trace ID, so any request can be found in Application Insights (ADR-0009, decision 3).
/// </summary>
public sealed class TraceIdHeaderTests(PortalFactory portal) : IClassFixture<PortalFactory>
{
    private const string HeaderName = "Trace-Id";
    private const int TraceIdLength = 32;

    [Fact]
    public async Task A_successful_response_carries_the_trace_id()
    {
        HttpClient client = portal.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/alive", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertTraceId(TraceIdOf(response));
    }

    [Fact]
    public async Task A_not_found_response_carries_the_trace_id()
    {
        HttpClient client = portal.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/api/nope", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertTraceId(TraceIdOf(response));
    }

    [Fact]
    public async Task A_failed_request_carries_the_same_trace_id_as_its_body()
    {
        HttpClient client = portal.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/test/throw");
        string admin = Identity.Header(Identity.AdminDirectoryId, Identity.AdminObjectId);
        request.Headers.Add(Identity.HeaderName, admin);

        HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        string headerTraceId = TraceIdOf(response);
        string bodyTraceId = BodyTraceIdOf(body);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        AssertTraceId(headerTraceId);
        Assert.Contains(headerTraceId, bodyTraceId);
    }

    private static string TraceIdOf(HttpResponseMessage response)
    {
        bool found = response.Headers.TryGetValues(HeaderName, out IEnumerable<string>? values);
        Assert.True(found, $"The response has no {HeaderName} header.");
        return Assert.Single(values!);
    }

    private static string BodyTraceIdOf(string body)
    {
        using var document = JsonDocument.Parse(body);
        JsonElement traceId = document.RootElement.GetProperty("traceId");
        return traceId.GetString()!;
    }

    private static void AssertTraceId(string traceId)
    {
        Assert.Equal(TraceIdLength, traceId.Length);
        Assert.True(traceId.All(Uri.IsHexDigit), $"'{traceId}' isn't a hex trace ID.");
    }
}
