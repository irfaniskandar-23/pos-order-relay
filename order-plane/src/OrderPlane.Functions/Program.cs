using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OrderPlane.Functions.Tokens;

FunctionsApplicationBuilder builder = FunctionsApplication.CreateBuilder(args);
// HTTP functions use ASP.NET Core's request and response types, the model Microsoft's guide recommends:
// https://learn.microsoft.com/azure/azure-functions/dotnet-isolated-process-guide#aspnet-core-integration
builder.ConfigureFunctionsWebApplication();
builder.AddServiceDefaults();

builder.Services.AddSingleton(TimeProvider.System);

// Grab's tokens (ADR-0022 §1). The settings are read when a token is asked for, not at startup, so the
// app still starts, and answers /alive, before they're set.
builder.Services.AddOptions<TokenSettings>().BindConfiguration(TokenSettings.Section);
builder.Services.AddOptions<OAuthClients>().BindConfiguration("OAuthClients");
builder.Services.AddSingleton<TokenService>();
builder.Services.AddSingleton<TokenChecker>();
// The in-memory key exists only in Development. Live, the key is in Key Vault, and its signer comes with
// the Key Vault itself (ADR-0022 action item 1). Until then a live token request fails.
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSingleton<ITokenKey, LocalTokenKey>();
}

builder.Build().Run();
