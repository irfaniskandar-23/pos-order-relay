using Microsoft.AspNetCore.Http;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Middleware;
using Microsoft.Extensions.Hosting;

namespace OrderPlane.Functions.Middleware;

/// <summary>
/// Gives every HTTP reply its trace ID, refusals included, so it runs first (ADR-0009, decision 3).
/// </summary>
internal sealed class TraceIdHeaderMiddleware : IFunctionsWorkerMiddleware
{
    public Task Invoke(FunctionContext context, FunctionExecutionDelegate next)
    {
        HttpContext? httpContext = context.GetHttpContext();
        if (httpContext is not null)
        {
            TraceIdHeader.AddWhenStarting(httpContext.Response);
        }

        return next(context);
    }
}
