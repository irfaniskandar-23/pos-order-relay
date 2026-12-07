using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Middleware;

namespace OrderPlane.Functions.Middleware;

/// <summary>
/// Turns an HTTP function's unhandled exception into a 500 with a ProblemDetails body, and logs it once.
/// Program.cs registers it for HTTP triggers only: a queue trigger must throw, so the runtime retries its message.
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
            // Not rethrown: the caller gets our reply instead. The body says nothing about the exception,
            // because callers are outside parties and a message can name a table or a vault.
            logger.LogError(exception, "Request failed: {ExceptionType}", exception.GetType().Name);

            // Set as the function's result, not written to the response after next(): Learn warns that
            // writing the response late isn't reliable with ASP.NET Core integration.
            context.GetInvocationResult().Value = new ObjectResult(new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "An unexpected error occurred.",
                Detail = "The request could not be completed.",
            })
            {
                StatusCode = StatusCodes.Status500InternalServerError,
            };
        }
    }
}
