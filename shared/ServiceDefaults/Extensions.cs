using Azure.Monitor.OpenTelemetry.Exporter;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.ServiceDiscovery;
using OpenTelemetry;
using OpenTelemetry.Instrumentation.AspNetCore;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Microsoft.Extensions.Hosting;

// Adds common Aspire services: service discovery, health checks, and OpenTelemetry.
// This project should be referenced by each service project in your solution.
// To learn more about using this project, see https://aka.ms/aspire/service-defaults
public static class Extensions
{
    private const string HealthEndpointPath = "/health";
    private const string AlivenessEndpointPath = "/alive";
    private const string OtlpEndpointSetting = "OTEL_EXPORTER_OTLP_ENDPOINT";
    private const string AppInsightsSetting = "APPLICATIONINSIGHTS_CONNECTION_STRING";
    private const string TokenLibraryLogs = "Azure.Identity";
    private const string SqlTextLogs = "Microsoft.EntityFrameworkCore.Database.Command";

    /// <summary>Telemetry, health checks and service discovery; the order plane's host traces its requests itself (ADR-0009, decision 3).</summary>
    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder, IncomingRequests incomingRequests = IncomingRequests.TracedHere) where TBuilder : IHostApplicationBuilder
    {
        builder.ConfigureOpenTelemetry(incomingRequests);

        builder.AddDefaultHealthChecks();

        builder.Services.AddServiceDiscovery();

        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            // No resilience handler by default. The template's AddStandardResilienceHandler() gives every
            // client retries and a circuit breaker, and the POS client must have neither: its retries are
            // scheduled messages, each recorded (ADR-0003 §7). A client that needs them adds them itself.

            // Turn on service discovery by default
            http.AddServiceDiscovery();
        });

        // Uncomment the following to restrict the allowed schemes for service discovery.
        // builder.Services.Configure<ServiceDiscoveryOptions>(options =>
        // {
        //     options.AllowedSchemes = ["https"];
        // });

        return builder;
    }

    public static TBuilder ConfigureOpenTelemetry<TBuilder>(this TBuilder builder, IncomingRequests incomingRequests) where TBuilder : IHostApplicationBuilder
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });
        QuietNoisyLibraries(builder.Logging);

        string applicationName = builder.Environment.ApplicationName;

        builder.Services.AddOpenTelemetry()
            .WithMetrics(metrics =>
            {
                metrics.AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation();
            })
            .WithTracing(tracing => AddTracing(tracing, applicationName, incomingRequests));

        builder.AddOpenTelemetryExporters();

        return builder;
    }

    /// <summary>
    /// Token fetches and SQL text log at Information on every call; the SQL span already records the SQL.
    /// </summary>
    private static void QuietNoisyLibraries(ILoggingBuilder logging)
    {
        logging.AddFilter(TokenLibraryLogs, LogLevel.Warning);
        logging.AddFilter(SqlTextLogs, LogLevel.Warning);
    }

    /// <summary>
    /// A host in front of the app already traces each request it forwards; tracing it here too would count it twice.
    /// <see href="https://learn.microsoft.com/azure/azure-functions/opentelemetry-howto#duplicate-request-telemetry"/>
    /// </summary>
    private static void AddTracing(TracerProviderBuilder tracing, string applicationName, IncomingRequests incomingRequests)
    {
        tracing.AddSource(applicationName);
        tracing.AddHttpClientInstrumentation();

        if (incomingRequests == IncomingRequests.TracedHere)
        {
            tracing.AddAspNetCoreInstrumentation(SkipHealthChecks);
        }
    }

    private static void SkipHealthChecks(AspNetCoreTraceInstrumentationOptions options)
    {
        options.Filter = IsNotHealthCheck;
    }

    private static bool IsNotHealthCheck(HttpContext context)
    {
        PathString path = context.Request.Path;
        if (path.StartsWithSegments(HealthEndpointPath))
        {
            return false;
        }

        return !path.StartsWithSegments(AlivenessEndpointPath);
    }

    /// <summary>
    /// What is measured is set above; each environment only picks where it goes: Aspire's dashboard or Application Insights.
    /// The exporter, never the distro, which would add its own instrumentation (ADR-0009, decision 3).
    /// </summary>
    private static TBuilder AddOpenTelemetryExporters<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        bool useOtlpExporter = !string.IsNullOrWhiteSpace(builder.Configuration[OtlpEndpointSetting]);
        if (useOtlpExporter)
        {
            builder.Services.AddOpenTelemetry().UseOtlpExporter();
        }

        bool useAzureMonitorExporter = !string.IsNullOrWhiteSpace(builder.Configuration[AppInsightsSetting]);
        if (useAzureMonitorExporter)
        {
            builder.Services.AddOpenTelemetry().UseAzureMonitorExporter();
        }

        return builder;
    }

    public static TBuilder AddDefaultHealthChecks<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
    {
        builder.Services.AddHealthChecks()
            // Add a default liveness check to ensure app is responsive
            .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"]);

        return builder;
    }

    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        // The alive check, in every environment: the deploy calls it (ADR-0025 §7). It runs only the checks
        // tagged "live", which never reach a database, so it costs no wakes. It answers with the build's
        // version, which is public, and none of the checks' details, which is what Aspire warns about:
        // https://aka.ms/aspire/healthchecks
        app.MapHealthChecks(AlivenessEndpointPath, new HealthCheckOptions
        {
            Predicate = r => r.Tags.Contains("live"),
            ResponseWriter = (context, report) => context.Response.WriteAsJsonAsync(AliveResponse.For(report.Status)),
        });

        // Every health check must pass for the app to be ready. From M1 that wakes the database,
        // so outside development it stays off (ADR-0025 §7).
        if (app.Environment.IsDevelopment())
        {
            app.MapHealthChecks(HealthEndpointPath);
        }

        return app;
    }
}
