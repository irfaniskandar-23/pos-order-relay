using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using OpsPortal.Api.Models;
using Xunit;

namespace OpsPortal.ApiTests;

/// <summary>
/// Who may call the ops API, and with which role (ADR-0023 §1 and §2, ADR-0027 §3).
/// </summary>
public sealed class SignInTests(PortalFactory portal) : IClassFixture<PortalFactory>
{
    private const string MePath = "/api/me";

    private const string ProblemJson = "application/problem+json";

    private const string Development = "Development";

    private const string EasyAuthSwitch = "WEBSITE_AUTH_ENABLED";

    private const string PublicReviewers = "Access:AllowPublicReviewers";

    private const string PretendPerson = "DevSignIn:UserId";

    private const string LandingPage = "<!doctype html><title>Order Relay Ops</title>";

    [Fact]
    public async Task No_identity_gets_401()
    {
        HttpClient client = portal.CreateClient();

        HttpResponseMessage response = await client.GetAsync(MePath, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(ProblemJson, response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task An_admin_sees_their_id_and_role()
    {
        string header = Identity.Header(Identity.AdminDirectoryId, Identity.AdminObjectId);

        MeDto me = await GetMeAsync(portal, header);

        Assert.Equal(Identity.AdminId, me.UserId);
        Assert.Equal("Admin", me.Role);
    }

    [Fact]
    public async Task Anyone_else_is_a_reviewer()
    {
        string header = Identity.Header(Identity.OtherDirectoryId, Identity.OtherObjectId);

        MeDto me = await GetMeAsync(portal, header);

        Assert.Equal(Identity.OtherId, me.UserId);
        Assert.Equal("Reviewer", me.Role);
    }

    [Fact]
    public async Task A_header_with_short_claim_names_signs_in()
    {
        string header = Identity.ShortHeader(Identity.AdminDirectoryId, Identity.AdminObjectId);

        MeDto me = await GetMeAsync(portal, header);

        Assert.Equal(Identity.AdminId, me.UserId);
        Assert.Equal("Admin", me.Role);
    }

    [Fact]
    public async Task The_name_comes_from_the_principal_name_header()
    {
        HttpClient client = portal.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, MePath);
        string header = Identity.Header(Identity.AdminDirectoryId, Identity.AdminObjectId);
        request.Headers.Add(Identity.HeaderName, header);
        request.Headers.Add(Identity.NameHeaderName, "name@example.com");

        HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        MeDto? me = await response.Content.ReadFromJsonAsync<MeDto>(TestContext.Current.CancellationToken);

        Assert.NotNull(me);
        Assert.Equal("name@example.com", me.Name);
    }

    [Fact]
    public async Task Without_the_name_header_the_name_is_null()
    {
        string header = Identity.Header(Identity.AdminDirectoryId, Identity.AdminObjectId);

        MeDto me = await GetMeAsync(portal, header);

        Assert.Null(me.Name);
    }

    [Fact]
    public async Task A_header_is_ignored_while_easy_auth_is_off()
    {
        WebApplicationFactory<Program> easyAuthOff = portal.WithWebHostBuilder(builder => builder.UseSetting(EasyAuthSwitch, "False"));
        string header = Identity.Header(Identity.AdminDirectoryId, Identity.AdminObjectId);

        HttpResponseMessage response = await SendAsync(easyAuthOff, header);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task An_unreadable_header_gets_401()
    {
        HttpResponseMessage response = await SendAsync(portal, "not base64 json!");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(ProblemJson, response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_header_without_the_object_id_gets_401()
    {
        string header = Identity.HeaderWithoutObjectId(Identity.AdminDirectoryId);

        HttpResponseMessage response = await SendAsync(portal, header);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_reviewer_is_shut_out_when_public_reviewers_are_off()
    {
        WebApplicationFactory<Program> closed = portal.WithWebHostBuilder(builder => builder.UseSetting(PublicReviewers, "false"));
        string header = Identity.Header(Identity.OtherDirectoryId, Identity.OtherObjectId);

        HttpResponseMessage response = await SendAsync(closed, header);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(ProblemJson, response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task On_a_laptop_the_pretend_person_signs_in()
    {
        WebApplicationFactory<Program> laptop = portal.WithWebHostBuilder(builder => OnALaptop(builder, "dev-reviewer"));

        MeDto me = await GetMeAsync(laptop, null);

        Assert.Equal("dev-reviewer", me.UserId);
        Assert.Equal("Reviewer", me.Role);
    }

    [Fact]
    public async Task On_a_laptop_the_header_is_ignored()
    {
        WebApplicationFactory<Program> laptop = portal.WithWebHostBuilder(builder => OnALaptop(builder, ""));
        string header = Identity.Header(Identity.AdminDirectoryId, Identity.AdminObjectId);

        HttpResponseMessage response = await SendAsync(laptop, header);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_landing_page_stays_open()
    {
        DirectoryInfo webRoot = Directory.CreateTempSubdirectory();
        string indexPath = Path.Combine(webRoot.FullName, "index.html");
        await File.WriteAllTextAsync(indexPath, LandingPage, TestContext.Current.CancellationToken);
        WebApplicationFactory<Program> withPage = portal.WithWebHostBuilder(builder => builder.UseWebRoot(webRoot.FullName));
        HttpClient client = withPage.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(LandingPage, body);
        webRoot.Delete(recursive: true);
    }

    private static void OnALaptop(IWebHostBuilder builder, string pretendPerson)
    {
        builder.UseEnvironment(Development);
        builder.UseSetting(PretendPerson, pretendPerson);
    }

    private static async Task<HttpResponseMessage> SendAsync(WebApplicationFactory<Program> app, string? header)
    {
        HttpClient client = app.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, MePath);
        if (header is not null)
        {
            request.Headers.Add(Identity.HeaderName, header);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task<MeDto> GetMeAsync(WebApplicationFactory<Program> app, string? header)
    {
        HttpResponseMessage response = await SendAsync(app, header);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        MeDto? me = await response.Content.ReadFromJsonAsync<MeDto>(TestContext.Current.CancellationToken);
        Assert.NotNull(me);
        return me;
    }
}
