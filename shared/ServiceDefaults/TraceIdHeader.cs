using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Microsoft.Extensions.Hosting;

/// <summary>
/// Gives every response its trace ID, so a caller or support staff can quote it (ADR-0009, decision 3).
/// </summary>
public static class TraceIdHeader
{
    public const string Name = "Trace-Id";

    /// <summary>The current trace's ID, which Application Insights calls <c>operation_Id</c>.</summary>
    private static string? Current()
    {
        Activity? activity = Activity.Current;
        if (activity is null)
        {
            return null;
        }

        return activity.TraceId.ToHexString();
    }

    /// <summary>Adds the <c>Trace-Id</c> header to every response, errors included.</summary>
    public static IApplicationBuilder UseTraceIdHeader(this IApplicationBuilder app)
    {
        return app.Use(AddHeaderWhenStartingAsync);
    }

    /// <summary>
    /// Read now, while the request's span is current; written as the response starts, after any error handler.
    /// The order plane's worker middleware calls it too, because a worker has no ASP.NET Core pipeline of its own.
    /// </summary>
    public static void AddWhenStarting(HttpResponse response)
    {
        string? traceId = Current();
        if (traceId is null)
        {
            return;
        }

        response.OnStarting(() => AddHeader(response, traceId));
    }

    private static Task AddHeaderWhenStartingAsync(HttpContext context, RequestDelegate next)
    {
        AddWhenStarting(context.Response);
        return next(context);
    }

    private static Task AddHeader(HttpResponse response, string traceId)
    {
        response.Headers[Name] = traceId;
        return Task.CompletedTask;
    }
}
