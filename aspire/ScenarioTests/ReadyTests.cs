using System.Net;
using System.Net.Http.Headers;
using AdminApi;
using Aspire.Hosting.Testing;
using GrabSimulator;
using Xunit;

/// <summary>
/// The demo's warm-up: <c>/health/ready</c> answers once the relay database does, and only to an admin (ADR-0022 §4).
/// </summary>
public class ReadyTests(RunningSystem system)
{
    [Fact]
    public async Task Ready_answers_200_to_an_admin_token()
    {
        string token = LocalAdminToken.Create(system.AdminKey, system.AdminAudience);
        using HttpRequestMessage request = new(HttpMethod.Get, "/" + AdminRoutes.Ready);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using HttpClient http = system.App.CreateHttpClient("order-plane");
        using HttpResponseMessage response = await http.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Ready_refuses_a_call_without_a_token()
    {
        using HttpClient http = system.App.CreateHttpClient("order-plane");
        using HttpResponseMessage response = await http.GetAsync("/" + AdminRoutes.Ready, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
