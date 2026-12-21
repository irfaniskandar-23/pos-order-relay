using System.Text.Json.Serialization;
using ErrorCatalog;
using Azure.Core;
using Azure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using OpsPortal.Api.Clients;
using OpsPortal.Api.Middleware;
using OpsPortal.Api.Repositories;
using OpsPortal.Api.Services;

const string RelayConnection = "relay";
const string OpsConnection = "ops";

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddControllers();
builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);
builder.Services.AddOpenApi();

IConfigurationSection accessSection = builder.Configuration.GetSection(AccessSettings.SectionName);
builder.Services.Configure<AccessSettings>(accessSection);

IConfigurationSection portalSection = builder.Configuration.GetSection(PortalSettings.SectionName);
builder.Services.Configure<PortalSettings>(portalSection);

builder.AddSqlServerDbContext<RelayDbContext>(RelayConnection, settings => settings.DisableHealthChecks = true);
builder.AddSqlServerDbContext<OpsDbContext>(OpsConnection, settings => settings.DisableHealthChecks = true);

OrderPlaneSettings orderPlane = new();
builder.Configuration.GetSection(OrderPlaneSettings.SectionName).Bind(orderPlane);
builder.Services.AddSingleton(orderPlane);
builder.Services.AddSingleton(OrderPlaneCredential(orderPlane, builder.Environment));
builder.Services.AddHttpClient<IOrderPlaneClient, OrderPlaneClient>(http => UseOrderPlane(http, orderPlane));

IConfigurationSection geminiSection = builder.Configuration.GetSection(GeminiSettings.SectionName);
builder.Services.Configure<GeminiSettings>(geminiSection);
builder.Services.AddHttpClient<IGeminiClient, GeminiClient>()
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<AssistantAllowance>();
builder.Services.AddSingleton(_ => StoreSetupGuide.Load());
builder.Services.AddSingleton<AssistantSources>();
builder.Services.AddScoped(services => new Lazy<IOrderPanelService>(services.GetRequiredService<IOrderPanelService>));
builder.Services.AddScoped<IAssistantHistoryRepository, AssistantHistoryRepository>();
builder.Services.AddScoped(services => new Lazy<IAssistantHistoryRepository>(services.GetRequiredService<IAssistantHistoryRepository>));
builder.Services.AddScoped<IAssistantService, AssistantService>();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(Catalog.Load());
builder.Services.AddSingleton<Masker>();
builder.Services.AddScoped<SignedInUser>();
builder.Services.AddScoped<IRelayRepository, RelayRepository>();
builder.Services.AddScoped<ISystemStatusService, SystemStatusService>();
builder.Services.AddScoped<IMerchantsService, MerchantsService>();
builder.Services.AddScoped<IOrdersService, OrdersService>();
builder.Services.AddScoped<IOrderPanelService, OrderPanelService>();
builder.Services.AddScoped<IReasonsService, ReasonsService>();
builder.Services.AddScoped<IAuditRepository, AuditRepository>();
builder.Services.AddScoped<IRerunService, RerunService>();

AuthenticationBuilder authentication = builder.Services.AddAuthentication(EasyAuthHandler.SchemeName);
authentication.AddScheme<AuthenticationSchemeOptions, EasyAuthHandler>(EasyAuthHandler.SchemeName, null);

AuthorizationBuilder authorization = builder.Services.AddAuthorizationBuilder();
authorization.AddPolicy(PortalRoles.PolicyName, policy => policy.RequireRole(PortalRoles.Admin, PortalRoles.Reviewer));

WebApplication app = builder.Build();
app.UseTraceIdHeader();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseMiddleware<SameOriginMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<SignedInUserMiddleware>();

app.MapDefaultEndpoints();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapStaticAssets();
ControllerActionEndpointConventionBuilder controllers = app.MapControllers();
controllers.RequireAuthorization(PortalRoles.PolicyName);

await MigrateOpsDatabaseInDevelopmentAsync(app);
app.Run();

/// <summary>Entra in Azure, through the portal's own identity; the AppHost's shared key on a laptop (ADR-0022 §4).</summary>
static TokenCredential OrderPlaneCredential(OrderPlaneSettings settings, IHostEnvironment environment)
{
    if (environment.IsDevelopment() && !string.IsNullOrEmpty(settings.LocalSigningKey))
    {
        return new LocalAdminCredential(settings.LocalSigningKey, settings.AdminApiClientId);
    }

    ManagedIdentityId identity = ManagedIdentityId.SystemAssigned;
    if (!string.IsNullOrEmpty(settings.IdentityClientId))
    {
        identity = ManagedIdentityId.FromUserAssignedClientId(settings.IdentityClientId);
    }

    return new ManagedIdentityCredential(identity);
}

/// <summary>The long timeout covers a cold order plane waking a paused database (ADR-0008).</summary>
static void UseOrderPlane(HttpClient http, OrderPlaneSettings settings)
{
    http.Timeout = TimeSpan.FromSeconds(150);
    if (string.IsNullOrEmpty(settings.BaseUrl))
    {
        return;
    }

    string baseUrl = settings.BaseUrl.TrimEnd('/') + "/";
    http.BaseAddress = new Uri(baseUrl);
}

/// <summary>Under Aspire the ops database starts empty; in Azure the deploy applies the migrations (ADR-0026 §3).</summary>
static async Task MigrateOpsDatabaseInDevelopmentAsync(WebApplication app)
{
    string? connectionString = app.Configuration.GetConnectionString(OpsConnection);
    if (!app.Environment.IsDevelopment() || string.IsNullOrEmpty(connectionString))
    {
        return;
    }

    await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
    OpsDbContext context = scope.ServiceProvider.GetRequiredService<OpsDbContext>();
    await context.Database.MigrateAsync();
}
