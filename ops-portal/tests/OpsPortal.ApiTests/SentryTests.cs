using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Sentry;
using Xunit;

namespace OpsPortal.ApiTests;

/// <summary>A Sentry DSN sends logs to Sentry, and never stops the portal starting, whatever else is set.</summary>
public sealed class SentryTests(PortalFactory portal) : IClassFixture<PortalFactory>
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

    [Fact]
    public void Sentry_starts_when_a_DSN_is_set()
    {
        WebApplicationFactory<Program> withSentry = portal.WithWebHostBuilder(AddSentryDsn);

        IHub sentry = withSentry.Services.GetRequiredService<IHub>();

        Assert.True(sentry.IsEnabled);
    }

    [Fact]
    public void Sentry_stays_off_without_a_DSN()
    {
        IHub? sentry = portal.Services.GetService<IHub>();

        Assert.Null(sentry);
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
