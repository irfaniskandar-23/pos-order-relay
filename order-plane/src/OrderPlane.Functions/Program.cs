using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.Hosting;

FunctionsApplicationBuilder builder = FunctionsApplication.CreateBuilder(args);
// HTTP functions use ASP.NET Core's request and response types, the model Microsoft's guide recommends:
// https://learn.microsoft.com/azure/azure-functions/dotnet-isolated-process-guide#aspnet-core-integration
builder.ConfigureFunctionsWebApplication();
builder.AddServiceDefaults();
builder.Build().Run();
