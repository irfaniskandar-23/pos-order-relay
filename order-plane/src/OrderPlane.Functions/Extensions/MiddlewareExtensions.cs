using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using OrderPlane.Functions.Middleware;

namespace Microsoft.Extensions.Hosting;

public static class MiddlewareExtensions
{
    private const string HttpTriggerType = "httpTrigger";
    private const string TriggerSuffix = "Trigger";

    /// <summary>
    /// Turns an HTTP function's unhandled exception into a 500 (ADR-0026 §1).
    /// </summary>
    public static FunctionsApplicationBuilder UseHttpExceptionHandling(this FunctionsApplicationBuilder builder)
    {
        builder.UseWhen<HttpExceptionMiddleware>(IsHttpTrigger);
        return builder;
    }

    /// <summary>
    /// Refuses a POST, PUT or PATCH without a JSON body (ADR-0022 §7).
    /// </summary>
    public static FunctionsApplicationBuilder UseRequestShapeCheck(this FunctionsApplicationBuilder builder)
    {
        builder.UseWhen<RequestShapeMiddleware>(IsHttpTrigger);
        return builder;
    }

    /// <summary>
    /// A queue trigger must throw instead, so the runtime retries its message.
    /// </summary>
    private static bool IsHttpTrigger(FunctionContext context)
    {
        string triggerType = context.FunctionDefinition.InputBindings.Values
            .First(binding => binding.Type.EndsWith(TriggerSuffix, StringComparison.Ordinal))
            .Type;

        return triggerType == HttpTriggerType;
    }
}
