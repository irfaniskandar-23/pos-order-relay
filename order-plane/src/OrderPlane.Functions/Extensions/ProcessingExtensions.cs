using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrderPlane.Functions.Adapters.KeyVault;
using OrderPlane.Functions.Adapters.Platforms;
using OrderPlane.Functions.Adapters.Platforms.Grab;
using OrderPlane.Functions.Adapters.Pos;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Core.Recovery;

namespace Microsoft.Extensions.Hosting;

public static class ProcessingExtensions
{
    private const string PosBaseAddressSetting = "Pos:BaseAddress";

    /// <summary>
    /// The AppHost's name for the mock POS, found by service discovery (M1.9 design).
    /// </summary>
    private const string LocalPosBaseAddress = "https+http://mock-pos";

    /// <summary>
    /// The processor: its services, the SQL, the POS keys and the POS client (ADR-0003 §6, §9).
    /// </summary>
    public static IHostApplicationBuilder AddProcessing(this IHostApplicationBuilder builder)
    {
        builder.Services.AddValidatedOptions<ProcessorOptions>(ProcessorOptions.SectionName);
        builder.Services.TryAddSingleton(TimeProvider.System);

        builder.Services.TryAddKeyedSingleton<IPlatformAdapter, GrabAdapter>(GrabAdapter.Code);
        builder.Services.TryAddSingleton<IPlatformAdapters, KeyedPlatformAdapters>();
        builder.Services.TryAddScoped<IUnitOfWork, RelayUnitOfWork>();

        builder.Services.AddSingleton<IPosKeys, ConfiguredPosKeys>();
        builder.Services.AddScoped<IProcessingRepository, ProcessingRepository>();
        builder.Services.AddScoped<IBreakerRepository, BreakerRepository>();
        builder.Services.AddScoped<IRecoveryRepository, RecoveryRepository>();
        builder.Services.AddScoped<ProcessingService>();
        builder.Services.AddScoped<HealthCheckService>();

        Uri posBaseAddress = ReadPosBaseAddress(builder.Configuration);
        builder.Services.AddHttpClient<IPos, HttpPos>((services, client) => ConfigurePosClient(services, client, posBaseAddress))
            .ConfigurePrimaryHttpMessageHandler(NoRedirects);

        return builder;
    }

    /// <summary>
    /// One timeout, and no retry handler: the processor decides what a failure means (ADR-0003 §7).
    /// </summary>
    private static void ConfigurePosClient(IServiceProvider services, HttpClient client, Uri posBaseAddress)
    {
        IOptions<ProcessorOptions> options = services.GetRequiredService<IOptions<ProcessorOptions>>();
        client.BaseAddress = posBaseAddress;
        client.Timeout = options.Value.PosCallTimeout;
    }

    /// <summary>
    /// A redirect is the POS's answer: following it would resend the POS key and turn the create into a GET.
    /// </summary>
    private static HttpMessageHandler NoRedirects()
    {
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
        };
    }

    private static Uri ReadPosBaseAddress(IConfiguration configuration)
    {
        string? configured = configuration[PosBaseAddressSetting];
        if (string.IsNullOrEmpty(configured))
        {
            return new Uri(LocalPosBaseAddress);
        }

        return new Uri(configured);
    }
}
