using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpsPortal.ApiTests;

/// <summary>The Sentry trial never stops the portal starting, whatever else is set.</summary>
public sealed class SentryTrialTests(PortalFactory portal) : IClassFixture<PortalFactory>
{
    private const string SentryDsnSetting = "Sentry:Dsn";

    private const string FakeDsn = "https://0000000000000000000000000000000a@o1.ingest.sentry.io/1";

    private const string AspireDashboardSetting = "OTEL_EXPORTER_OTLP_ENDPOINT";

    private const string FakeDashboard = "http://localhost:4317";

    [Fact]
    public async Task The_portal_starts_with_a_Sentry_DSN()
    {
        WebApplicationFactory<Program> withSentry = portal.WithWebHostBuilder(AddSentryDsn);
        HttpClient client = withSentry.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/alive", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_portal_starts_with_a_Sentry_DSN_and_the_Aspire_dashboard()
    {
        WebApplicationFactory<Program> withBoth = portal.WithWebHostBuilder(AddSentryDsnAndDashboard);
        HttpClient client = withBoth.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/alive", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static void AddSentryDsn(IWebHostBuilder builder)
    {
        builder.UseSetting(SentryDsnSetting, FakeDsn);
    }

    private static void AddSentryDsnAndDashboard(IWebHostBuilder builder)
    {
        builder.UseSetting(SentryDsnSetting, FakeDsn);
        builder.UseSetting(AspireDashboardSetting, FakeDashboard);
    }
}
