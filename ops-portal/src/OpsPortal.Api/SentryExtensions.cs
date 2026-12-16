using OpenTelemetry.Trace;
using Sentry.AspNetCore;

namespace OpsPortal.Api;

/// <summary>A trial of Sentry next to Application Insights, switched on by a DSN setting.</summary>
public static class SentryExtensions
{
    private const string DsnSetting = "Sentry:Dsn";

    private const string AspireDashboardSetting = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>
    /// Sends spans to Sentry through OpenTelemetry, and exceptions and logs through Sentry's SDK.
    /// <see href="https://docs.sentry.io/platforms/dotnet/guides/aspnetcore/tracing/instrumentation/opentelemetry-otlp/"/>
    /// </summary>
    public static WebApplicationBuilder AddSentryWhenSet(this WebApplicationBuilder builder)
    {
        string? dsn = builder.Configuration[DsnSetting];
        if (string.IsNullOrWhiteSpace(dsn))
        {
            return builder;
        }

        if (IsAspireDashboardSet(builder))
        {
            return builder;
        }

        builder.WebHost.UseSentry(options => UseOpenTelemetrySpans(options, dsn));
        builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddSentryOtlpExporter(dsn));
        return builder;
    }

    /// <summary>
    /// Sentry's exporter can't sit beside the dashboard's <c>UseOtlpExporter</c>, so locally the dashboard wins.
    /// <see href="https://github.com/open-telemetry/opentelemetry-dotnet/blob/main/src/OpenTelemetry.Exporter.OpenTelemetryProtocol/README.md"/>
    /// </summary>
    private static bool IsAspireDashboardSet(WebApplicationBuilder builder)
    {
        string? endpoint = builder.Configuration[AspireDashboardSetting];
        return !string.IsNullOrWhiteSpace(endpoint);
    }

    /// <summary>Warnings become Issues, every log line is kept, and OpenTelemetry stays the only source of spans.</summary>
    private static void UseOpenTelemetrySpans(SentryAspNetCoreOptions options, string dsn)
    {
        options.Dsn = dsn;
        options.MinimumEventLevel = LogLevel.Warning;
        options.EnableLogs = true;
        options.UseOtlp();
    }
}
