using Microsoft.Azure.Functions.Worker.Builder;
using OrderPlane.Functions.Middleware;

FunctionsApplicationBuilder builder = FunctionsApplication.CreateBuilder(args);

// HTTP functions use ASP.NET Core's request and response types, the model Microsoft's guide recommends:
// https://learn.microsoft.com/azure/azure-functions/dotnet-isolated-process-guide#aspnet-core-integration
builder.ConfigureFunctionsWebApplication();
builder.AddServiceDefaults();

// HTTP triggers only: a queue trigger must throw, so the runtime retries its message (ADR-0026 §1).
builder.UseWhen<HttpExceptionMiddleware>(context =>
    context.FunctionDefinition.InputBindings.Values
        .First(binding => binding.Type.EndsWith("Trigger", StringComparison.Ordinal)).Type == "httpTrigger");

builder.Build().Run();
