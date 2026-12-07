using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Middleware;

namespace OrderPlane.Functions.Middleware;

/// <summary>
/// Logs an HTTP function's unhandled exception once, and replies 500 without revealing it to outside callers.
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
        catch (Exception exception)
        {
            logger.LogError(exception, "Request failed: {ExceptionType}", exception.GetType().Name);
            context.GetInvocationResult().Value = CreateServerError();
        }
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
