using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using OrderPlane.Functions.Functions.Admin;
using OrderPlane.Functions.Functions.Ingest;
using OrderPlane.Functions.Middleware;

namespace Microsoft.Extensions.Hosting;

public static class MiddlewareExtensions
{
    private const string HttpTriggerType = "httpTrigger";
    private const string TriggerSuffix = "Trigger";

    /// <summary>
    /// Puts the trace ID on every HTTP reply (ADR-0009, decision 3).
    /// </summary>
    public static FunctionsApplicationBuilder UseTraceIdHeader(this FunctionsApplicationBuilder builder)
    {
        builder.UseWhen<TraceIdHeaderMiddleware>(IsHttpTrigger);
        return builder;
    }

    /// <summary>
    /// Puts each HTTP reply's status code on the function's span; registered before exception handling, so it sees the 500 too.
    /// </summary>
    public static FunctionsApplicationBuilder UseResponseStatusOnSpan(this FunctionsApplicationBuilder builder)
    {
        builder.UseWhen<ResponseStatusMiddleware>(IsHttpTrigger);
        return builder;
    }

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
    /// Checks Grab's token on the webhook, before the request shape check (ADR-0022 §1).
    /// </summary>
    public static FunctionsApplicationBuilder UseGrabTokenCheck(this FunctionsApplicationBuilder builder)
    {
        builder.UseWhen<GrabTokenMiddleware>(IsWebhook);
        return builder;
    }

    /// <summary>
    /// Checks the Entra token and <c>Orders.Admin</c> role on every admin function (ADR-0022 §4).
    /// </summary>
    public static FunctionsApplicationBuilder UseAdminTokenCheck(this FunctionsApplicationBuilder builder)
    {
        builder.UseWhen<AdminTokenMiddleware>(IsAdmin);
        return builder;
    }

    private static bool IsAdmin(FunctionContext context)
    {
        return context.FunctionDefinition.Name.StartsWith(RerunFunction.NamePrefix, StringComparison.Ordinal);
    }

    private static bool IsWebhook(FunctionContext context)
    {
        return context.FunctionDefinition.Name == WebhookFunction.Name;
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
