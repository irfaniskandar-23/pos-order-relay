using Microsoft.Extensions.DependencyInjection;
using OrderPlane.Functions.Adapters.Platforms;
using OrderPlane.Functions.Adapters.Platforms.Grab;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Core.Ingest;
using OrderPlane.Functions.Core.Ports;

namespace Microsoft.Extensions.Hosting;

public static class IngestExtensions
{
    /// <summary>
    /// The webhook's save: platform adapters, repositories and the ingest service (ADR-0003 §2, ADR-0007).
    /// </summary>
    public static IHostApplicationBuilder AddIngest(this IHostApplicationBuilder builder)
    {
        builder.Services.AddKeyedSingleton<IPlatformAdapter, GrabAdapter>(GrabAdapter.Code);
        builder.Services.AddSingleton<IPlatformAdapters, KeyedPlatformAdapters>();

        builder.Services.AddScoped<IOrderRepository, OrderRepository>();
        builder.Services.AddScoped<IOutboxRepository, OutboxRepository>();
        builder.Services.AddScoped<IUnitOfWork, RelayUnitOfWork>();
        builder.Services.AddScoped<IngestService>();

        return builder;
    }
}
