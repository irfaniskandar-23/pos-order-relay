using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Middleware;
using OrderPlane.Functions.Core.Tokens;
using OrderPlane.Functions.Extensions;
using OrderPlane.Functions.Functions.Tokens;
using OrderPlane.Functions.Models.Tokens;

namespace OrderPlane.Functions.Middleware;

/// <summary>
/// Turns a caller's invalid JSON body into a 400, and any other exception into a 500 that reveals nothing (ADR-0026).
/// <see href="https://learn.microsoft.com/azure/azure-functions/dotnet-isolated-process-guide#middleware"/>
/// </summary>
internal sealed class HttpExceptionMiddleware(ILogger<HttpExceptionMiddleware> logger) : IFunctionsWorkerMiddleware
{
    public async Task Invoke(FunctionContext context, FunctionExecutionDelegate next)
    {
        try
        {
            await next(context);
        }
        catch (InvalidJsonBodyException exception)
        {
            logger.LogWarning(exception, "Refused a request whose body isn't valid JSON");
            context.GetInvocationResult().Value = CreateBadBodyReply(context.FunctionDefinition.Name);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Request failed: {ExceptionType}", exception.GetType().Name);
            MarkSpanFailed(exception);
            context.GetInvocationResult().Value = CreateServerError();
        }
    }

    /// <summary>
    /// The exception is caught here, so the span would otherwise look successful in Application Insights.
    /// <see href="https://opentelemetry.io/docs/specs/otel/trace/exceptions/"/>
    /// </summary>
    private static void MarkSpanFailed(Exception exception)
    {
        Activity? span = Activity.Current;
        if (span is null)
        {
            return;
        }

        span.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
        span.AddException(exception);
    }

    /// <summary>
    /// The token function answers in OAuth's shape (RFC 6749 §5.2); every other function in problem details.
    /// </summary>
    private static ObjectResult CreateBadBodyReply(string functionName)
    {
        if (functionName == TokenFunction.Name)
        {
            return new BadRequestObjectResult(new TokenErrorDto(OAuthErrors.InvalidRequest));
        }

        ProblemDetails problem = new()
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "The request body isn't valid JSON.",
        };

        return new BadRequestObjectResult(problem);
    }

    /// <summary>
    /// Set as the function's result: writing the response after <c>next</c> isn't reliable with ASP.NET Core integration.
    /// </summary>
    private static ObjectResult CreateServerError()
    {
        ProblemDetails problem = new()
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "An unexpected error occurred.",
            Detail = "The request could not be completed.",
        };

        ObjectResult result = new(problem);
        result.StatusCode = StatusCodes.Status500InternalServerError;
        return result;
    }
}
