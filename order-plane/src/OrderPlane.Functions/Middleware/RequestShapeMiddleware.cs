using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Middleware;
using Microsoft.Net.Http.Headers;

namespace OrderPlane.Functions.Middleware;

/// <summary>
/// Refuses a POST, PUT or PATCH without a JSON body before the function runs (ADR-0022 §7).
/// </summary>
internal sealed class RequestShapeMiddleware : IFunctionsWorkerMiddleware
{
    private const string JsonMediaType = "application/json";

    public async Task Invoke(FunctionContext context, FunctionExecutionDelegate next)
    {
        HttpContext? httpContext = context.GetHttpContext();
        if (httpContext is null || !CarriesABody(httpContext.Request.Method))
        {
            await next(context);
            return;
        }

        if (!HasBody(httpContext))
        {
            Refuse(context, StatusCodes.Status400BadRequest, "The request has no body.");
            return;
        }

        if (!IsJson(httpContext.Request.ContentType))
        {
            Refuse(context, StatusCodes.Status415UnsupportedMediaType, "The body must be application/json.");
            return;
        }

        await next(context);
    }

    private static bool CarriesABody(string method)
    {
        return HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsPatch(method);
    }

    /// <summary>
    /// Asks the server rather than reading the body, so the function can still read it.
    /// <see href="https://learn.microsoft.com/dotnet/api/microsoft.aspnetcore.http.features.ihttprequestbodydetectionfeature.canhavebody"/>
    /// </summary>
    private static bool HasBody(HttpContext httpContext)
    {
        IHttpRequestBodyDetectionFeature detection = httpContext.Features.GetRequiredFeature<IHttpRequestBodyDetectionFeature>();
        return detection.CanHaveBody;
    }

    /// <summary>
    /// Ignores parameters and letter case, so <c>Application/JSON; charset=utf-8</c> passes.
    /// </summary>
    private static bool IsJson(string? contentType)
    {
        if (!MediaTypeHeaderValue.TryParse(contentType, out MediaTypeHeaderValue? parsed))
        {
            return false;
        }

        string? mediaType = parsed.MediaType.Value;
        return string.Equals(mediaType, JsonMediaType, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Set as the function's result instead of running it, like <see cref="HttpExceptionMiddleware"/>.
    /// </summary>
    private static void Refuse(FunctionContext context, int statusCode, string title)
    {
        ProblemDetails problem = new()
        {
            Status = statusCode,
            Title = title,
        };

        ObjectResult result = new(problem);
        result.StatusCode = statusCode;
        context.GetInvocationResult().Value = result;
    }
}
