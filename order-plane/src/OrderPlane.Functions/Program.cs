using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.Hosting;

FunctionsApplicationBuilder builder = FunctionsApplication.CreateBuilder(args);

builder.ConfigureFunctionsWebApplication();
builder.AddServiceDefaults();
builder.AddKeyVaultSecrets();
builder.UseHttpExceptionHandling();
builder.UseGrabTokenCheck();
builder.UseRequestShapeCheck();
builder.AddOAuth();
builder.AddRelayDatabase();
builder.AddOrderQueue();
builder.AddIngest();
builder.AddProcessing();
builder.AddRecovery();

IHost host = builder.Build();
await host.MigrateRelayDatabaseInDevelopmentAsync();
host.Run();
