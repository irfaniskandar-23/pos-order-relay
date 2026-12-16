using System.Diagnostics;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Middleware;

namespace OrderPlane.Functions.Middleware;

/// <summary>
/// Puts the reply's status code on the function's span, which stands in for the request span (ADR-0009, decision 3).
/// <see href="https://opentelemetry.io/docs/specs/semconv/http/http-spans/"/>
/// </summary>
public sealed class ResponseStatusMiddleware : IFunctionsWorkerMiddleware
{
    private const string StatusCodeTag = "http.response.status_code";
    private const int DefaultStatus = 200;

    public async Task Invoke(FunctionContext context, FunctionExecutionDelegate next)
    {
        await next(context);

        Activity? span = Activity.Current;
        int? status = StatusOf(context.GetInvocationResult().Value);
        if (span is null || status is null)
        {
            return;
        }

        span.SetTag(StatusCodeTag, status.Value);
    }

    /// <summary>A result with no status of its own, such as a plain <c>ObjectResult</c>, answers 200.</summary>
    public static int? StatusOf(object? result)
    {
        if (result is not IStatusCodeActionResult actionResult)
        {
            return null;
        }

        if (actionResult.StatusCode is null)
        {
            return DefaultStatus;
        }

        return actionResult.StatusCode.Value;
    }
}
