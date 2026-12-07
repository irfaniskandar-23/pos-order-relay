using Microsoft.Azure.Functions.Worker.Builder;

FunctionsApplicationBuilder builder = FunctionsApplication.CreateBuilder(args);

builder.ConfigureFunctionsWebApplication();
builder.AddServiceDefaults();
builder.AddKeyVaultSecrets();
builder.UseHttpExceptionHandling();
builder.UseRequestShapeCheck();
builder.AddOAuth();

builder.Build().Run();
