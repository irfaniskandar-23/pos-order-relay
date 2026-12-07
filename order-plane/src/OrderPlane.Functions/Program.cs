using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.Hosting;

FunctionsApplicationBuilder builder = FunctionsApplication.CreateBuilder(args);

builder.ConfigureFunctionsWebApplication();
builder.AddServiceDefaults();
builder.AddKeyVaultSecrets();
builder.UseHttpExceptionHandling();
builder.UseRequestShapeCheck();
builder.AddOAuth();
builder.AddRelayDatabase();

IHost host = builder.Build();
await host.MigrateRelayDatabaseInDevelopmentAsync();
host.Run();
