using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpsPortal.ApiTests;

/// <summary>The API's OpenAPI document and its Scalar page: on a laptop, never on the live site (ADR-0027 §6).</summary>
public sealed class OpenApiTests(PortalFactory portal) : IClassFixture<PortalFactory>
{
    private const string DocumentPath = "/openapi/v1.json";

    private const string ApiPagePath = "/scalar";

    private const string Development = "Development";

    [Theory]
    [InlineData(DocumentPath)]
    [InlineData(ApiPagePath)]
    public async Task The_live_site_does_not_serve_the_api_document_or_its_page(string path)
    {
        HttpClient client = portal.CreateClient();

        HttpResponseMessage response = await client.GetAsync(path, Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task On_a_laptop_the_api_page_opens()
    {
        WebApplicationFactory<Program> laptop = portal.WithWebHostBuilder(OnALaptop);
        HttpClient client = laptop.CreateClient();

        HttpResponseMessage response = await client.GetAsync(ApiPagePath, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task On_a_laptop_the_api_document_describes_the_order_drawer()
    {
        WebApplicationFactory<Program> laptop = portal.WithWebHostBuilder(OnALaptop);
        HttpClient client = laptop.CreateClient();

        string json = await client.GetStringAsync(DocumentPath, Ct);

        using var document = JsonDocument.Parse(json);
        JsonElement paths = document.RootElement.GetProperty("paths");
        JsonElement schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        Assert.True(paths.TryGetProperty("/api/orders/{platform}/{platformOrderId}", out _));
        Assert.True(schemas.TryGetProperty("OrderPanelDto", out _));
    }

    private static void OnALaptop(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Development);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
