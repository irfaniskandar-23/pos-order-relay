using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

namespace OpsPortal.ApiTests;

/// <summary>
/// The real portal in memory, run as Production like Azure, never the default Development (ADR-0027 §7).
/// </summary>
public sealed class PortalFactory : WebApplicationFactory<Program>
{
    private const string AzureEnvironment = "Production";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(AzureEnvironment);
        builder.ConfigureTestServices(AddTestControllers);
    }

    /// <summary>Adds the test-only controllers, so the app never ships them.</summary>
    private static void AddTestControllers(IServiceCollection services)
    {
        IMvcBuilder mvc = services.AddControllers();
        mvc.AddApplicationPart(typeof(PortalFactory).Assembly);
    }
}
