using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Middleware;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;
using OrderPlane.Functions.Access;

namespace OrderPlane.Functions.Middleware;

/// <summary>
/// Refuses an admin call without an Entra token carrying <c>Orders.Admin</c> (ADR-0022 §4).
/// </summary>
internal sealed class AdminTokenMiddleware(ILogger<AdminTokenMiddleware> logger) : IFunctionsWorkerMiddleware
{
    public async Task Invoke(FunctionContext context, FunctionExecutionDelegate next)
    {
        HttpContext? httpContext = context.GetHttpContext();
        if (httpContext is null)
        {
            await next(context);
            return;
        }

        AdminTokenCheck tokenCheck = context.InstanceServices.GetRequiredService<AdminTokenCheck>();
        string? authorization = httpContext.Request.Headers.Authorization;
        AdminAccess access = await tokenCheck.CheckAsync(authorization);
        if (access.Decision.IsAllowed)
        {
            logger.LogInformation("Admin call to {Function} by caller {CallerId}", context.FunctionDefinition.Name, access.CallerId);
            await next(context);
            return;
        }

        httpContext.Response.Headers[HeaderNames.WWWAuthenticate] = access.Decision.Challenge;
        context.GetInvocationResult().Value = Refusal(access.Decision);
    }

    /// <summary>
    /// A 403 token is valid but lacks the role; a 401 has no usable token.
    /// </summary>
    private static ObjectResult Refusal(AccessDecision decision)
    {
        string title = "The request needs a valid admin access token.";
        if (decision.StatusCode == StatusCodes.Status403Forbidden)
        {
            title = "The access token doesn't have the Orders.Admin role.";
        }

        ProblemDetails problem = new()
        {
            Status = decision.StatusCode,
            Title = title,
        };

        ObjectResult result = new(problem);
        result.StatusCode = decision.StatusCode;
        return result;
    }
}
