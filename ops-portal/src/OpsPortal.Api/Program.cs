using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using OpsPortal.Api.Middleware;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddControllers();
builder.Services.AddProblemDetails();

IConfigurationSection accessSection = builder.Configuration.GetSection(AccessSettings.SectionName);
builder.Services.Configure<AccessSettings>(accessSection);

AuthenticationBuilder authentication = builder.Services.AddAuthentication(EasyAuthHandler.SchemeName);
authentication.AddScheme<AuthenticationSchemeOptions, EasyAuthHandler>(EasyAuthHandler.SchemeName, null);

AuthorizationBuilder authorization = builder.Services.AddAuthorizationBuilder();
authorization.AddPolicy(PortalRoles.PolicyName, policy => policy.RequireRole(PortalRoles.Admin, PortalRoles.Reviewer));

WebApplication app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

app.MapDefaultEndpoints();
app.MapGet("/", () => "Hello World!");
ControllerActionEndpointConventionBuilder controllers = app.MapControllers();
controllers.RequireAuthorization(PortalRoles.PolicyName);

app.Run();
