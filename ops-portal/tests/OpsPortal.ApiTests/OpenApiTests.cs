using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpsPortal.ApiTests;

/// <summary>The API's OpenAPI document: served on a laptop, never on the live site (ADR-0027 §6).</summary>
public sealed class OpenApiTests(PortalFactory portal) : IClassFixture<PortalFactory>
{
    private const string DocumentPath = "/openapi/v1.json";

    private const string Development = "Development";

    [Fact]
    public async Task The_live_site_does_not_serve_the_api_document()
    {
        HttpClient client = portal.CreateClient();

        HttpResponseMessage response = await client.GetAsync(DocumentPath, Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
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

    [Fact]
    public async Task On_a_laptop_the_periods_are_named_as_in_the_url()
    {
        WebApplicationFactory<Program> laptop = portal.WithWebHostBuilder(OnALaptop);
        HttpClient client = laptop.CreateClient();

        string json = await client.GetStringAsync(DocumentPath, Ct);

        using var document = JsonDocument.Parse(json);
        JsonElement period = document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("OrderPeriod");
        string?[] names = period.GetProperty("enum")
            .EnumerateArray()
            .Select(name => name.GetString())
            .ToArray();
        Assert.Equal(["lastHour", "today", "yesterday", "last7Days"], names);
    }

    private static void OnALaptop(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Development);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
