using Microsoft.Azure.Functions.Worker.OpenTelemetry;
using Microsoft.Extensions.DependencyInjection;

namespace Microsoft.Extensions.Hosting;

public static class TracingExtensions
{
    /// <summary>
    /// Telemetry from ServiceDefaults, plus a span for each function run; the host sends nothing to Sentry (ADR-0009, decision 3).
    /// <see href="https://learn.microsoft.com/azure/azure-functions/opentelemetry-howto#enable-opentelemetry-in-your-app"/>
    /// </summary>
    public static IHostApplicationBuilder AddWorkerTelemetry(this IHostApplicationBuilder builder)
    {
        builder.AddServiceDefaults();
        builder.Services.AddOpenTelemetry().UseFunctionsWorkerDefaults();
        return builder;
    }
}
