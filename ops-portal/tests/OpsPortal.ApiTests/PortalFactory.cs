using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;

namespace OpsPortal.ApiTests;

/// <summary>
/// The real portal in memory, run as Production like Azure, with App Service's sign-in on (ADR-0027 §7).
/// </summary>
public sealed class PortalFactory : WebApplicationFactory<Program>
{
    private const string AzureEnvironment = "Production";

    private const string EasyAuthSwitch = "WEBSITE_AUTH_ENABLED";

    private const string FirstAdmin = "Access:AdminUserIds:0";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(AzureEnvironment);
        builder.UseSetting(EasyAuthSwitch, "True");
        builder.UseSetting(FirstAdmin, Identity.AdminId);
        builder.ConfigureTestServices(AddTestControllers);
    }

    /// <summary>Adds the test-only controllers, so the app never ships them.</summary>
    private static void AddTestControllers(IServiceCollection services)
    {
        IMvcBuilder mvc = services.AddControllers();
        mvc.AddApplicationPart(typeof(PortalFactory).Assembly);
    }
}
