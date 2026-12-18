using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using OrderPlane.Functions.Access;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Admin;
using OrderPlane.Functions.Core.Ports;

namespace Microsoft.Extensions.Hosting;

public static class AdminExtensions
{
    /// <summary>
    /// The admin door's token check, the re-run and the warm-up (ADR-0022 §4, ADR-0014 §4, ADR-0008).
    /// </summary>
    public static IHostApplicationBuilder AddAdmin(this IHostApplicationBuilder builder)
    {
        builder.Services.AddOptions<AdminApiOptions>().BindConfiguration(AdminApiOptions.SectionName);

        bool isDevelopment = builder.Environment.IsDevelopment();
        builder.Services.AddSingleton(services => CreateAdminTokenCheck(services, isDevelopment));
        builder.Services.AddScoped<IRerunRepository, RerunRepository>();
        builder.Services.AddScoped<RerunService>();
        builder.Services.AddScoped<IReadyRepository, ReadyRepository>();
        builder.Services.AddScoped<ReadyService>();

        return builder;
    }

    /// <summary>
    /// Entra when it's set up; the local key in Development only; otherwise a door that refuses everyone.
    /// </summary>
    private static AdminTokenCheck CreateAdminTokenCheck(IServiceProvider services, bool isDevelopment)
    {
        AdminApiOptions options = services.GetRequiredService<IOptions<AdminApiOptions>>().Value;
        TokenValidationParameters? parameters = null;

        if (!string.IsNullOrEmpty(options.TenantId) && !string.IsNullOrEmpty(options.Audience))
        {
            ConfigurationManager<OpenIdConnectConfiguration> signingKeys = AdminTokenCheck.EntraSigningKeys(options.TenantId);
            parameters = AdminTokenCheck.ForEntra(options.TenantId, options.Audience, signingKeys);
        }

        if (isDevelopment && !string.IsNullOrEmpty(options.LocalSigningKey) && !string.IsNullOrEmpty(options.Audience))
        {
            parameters = AdminTokenCheck.ForLocal(options.Audience, options.LocalSigningKey);
        }

        return new AdminTokenCheck(parameters);
    }
}
