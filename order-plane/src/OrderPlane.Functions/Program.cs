using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.Hosting;

FunctionsApplicationBuilder builder = FunctionsApplication.CreateBuilder(args);

builder.ConfigureFunctionsWebApplication();
builder.AddWorkerTelemetry();
builder.AddKeyVaultSecrets();
builder.UseTraceIdHeader();
builder.UseResponseStatusOnSpan();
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
