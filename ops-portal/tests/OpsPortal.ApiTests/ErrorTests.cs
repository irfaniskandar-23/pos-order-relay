using System.Net;
using Xunit;

namespace OpsPortal.ApiTests;

/// <summary>
/// Every error reaches the browser as Problem Details JSON, never a stack trace (ADR-0027 §4).
/// <see href="https://learn.microsoft.com/aspnet/core/fundamentals/error-handling-api"/>
/// </summary>
public sealed class ErrorTests(PortalFactory portal) : IClassFixture<PortalFactory>
{
    private const string ProblemJson = "application/problem+json";
    private const string TraceIdField = "\"traceId\"";

    [Fact]
    public async Task An_unknown_route_answers_problem_details()
    {
        HttpClient client = portal.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/api/nope", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(ProblemJson, response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_throwing_route_hides_the_exception()
    {
        HttpClient client = portal.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/test/throw");
        string admin = Identity.Header(Identity.AdminDirectoryId, Identity.AdminObjectId);
        request.Headers.Add(Identity.HeaderName, admin);

        HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(ProblemJson, response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(ThrowingController.SecretDetail, body);
    }

    [Fact]
    public async Task An_error_carries_its_trace_id()
    {
        HttpClient client = portal.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/api/nope", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Contains(TraceIdField, body);
    }

    [Fact]
    public async Task The_alive_check_still_answers()
    {
        HttpClient client = portal.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/alive", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
