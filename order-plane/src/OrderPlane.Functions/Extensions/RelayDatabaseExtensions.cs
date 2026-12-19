using Aspire.Microsoft.EntityFrameworkCore.SqlServer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrderPlane.Functions.Adapters.Sql;

namespace Microsoft.Extensions.Hosting;

public static class RelayDatabaseExtensions
{
    private const string ConnectionName = "relay";

    /// <summary>
    /// The relay database, one context per function execution, with retries (ADR-0026 §2).
    /// <see href="https://aspire.dev/integrations/databases/efcore/sql-server/sql-server-connect/"/>
    /// </summary>
    public static IHostApplicationBuilder AddRelayDatabase(this IHostApplicationBuilder builder)
    {
        builder.AddSqlServerDbContext<RelayDbContext>(ConnectionName, TurnOffHealthCheck);
        return builder;
    }

    /// <summary>
    /// Development only: live migrations run in the deploy, never at a cold start (ADR-0026 §3).
    /// </summary>
    public static async Task MigrateRelayDatabaseInDevelopmentAsync(this IHost host)
    {
        IHostEnvironment environment = host.Services.GetRequiredService<IHostEnvironment>();
        IConfiguration configuration = host.Services.GetRequiredService<IConfiguration>();
        string? connectionString = configuration.GetConnectionString(ConnectionName);

        if (!environment.IsDevelopment() || string.IsNullOrEmpty(connectionString))
        {
            return;
        }

        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        RelayDbContext context = scope.ServiceProvider.GetRequiredService<RelayDbContext>();
        await context.Database.MigrateAsync();
    }

    /// <summary>
    /// A health check could wake the free database, so only <c>/health/ready</c> touches it, when asked (ADR-0008).
    /// </summary>
    private static void TurnOffHealthCheck(MicrosoftEntityFrameworkCoreSqlServerSettings settings)
    {
        settings.DisableHealthChecks = true;
    }
}
