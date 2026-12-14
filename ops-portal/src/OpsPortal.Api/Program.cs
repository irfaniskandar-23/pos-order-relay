using System.Text.Json.Serialization;
using ErrorCatalog;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using OpsPortal.Api.Middleware;
using OpsPortal.Api.Repositories;
using OpsPortal.Api.Services;
using Scalar.AspNetCore;

const string RelayConnection = "relay";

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
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(Catalog.Load());
builder.Services.AddSingleton<Masker>();
builder.Services.AddScoped<SignedInUser>();
builder.Services.AddScoped<IRelayRepository, RelayRepository>();
builder.Services.AddScoped<ISystemStatusService, SystemStatusService>();
builder.Services.AddScoped<IMerchantsService, MerchantsService>();
builder.Services.AddScoped<IOrdersService, OrdersService>();
builder.Services.AddScoped<IOrderPanelService, OrderPanelService>();

AuthenticationBuilder authentication = builder.Services.AddAuthentication(EasyAuthHandler.SchemeName);
authentication.AddScheme<AuthenticationSchemeOptions, EasyAuthHandler>(EasyAuthHandler.SchemeName, null);

AuthorizationBuilder authorization = builder.Services.AddAuthorizationBuilder();
authorization.AddPolicy(PortalRoles.PolicyName, policy => policy.RequireRole(PortalRoles.Admin, PortalRoles.Reviewer));

WebApplication app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<SignedInUserMiddleware>();

app.MapDefaultEndpoints();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(options => options.WithTitle("Ops portal API"));
}

RouteHandlerBuilder landing = app.MapGet("/", () => "Hello World!");
landing.ExcludeFromDescription();
ControllerActionEndpointConventionBuilder controllers = app.MapControllers();
controllers.RequireAuthorization(PortalRoles.PolicyName);

app.Run();
