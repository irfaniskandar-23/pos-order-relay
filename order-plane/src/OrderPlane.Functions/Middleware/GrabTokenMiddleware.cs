using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Middleware;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using OrderPlane.Functions.Access;

namespace OrderPlane.Functions.Middleware;

/// <summary>
/// Refuses a webhook call without Grab's token before anything else reads it (ADR-0022 §1).
/// <see href="https://www.rfc-editor.org/rfc/rfc6750#section-3"/>
/// </summary>
internal sealed class GrabTokenMiddleware : IFunctionsWorkerMiddleware
{
    public async Task Invoke(FunctionContext context, FunctionExecutionDelegate next)
    {
        HttpContext? httpContext = context.GetHttpContext();
        if (httpContext is null)
        {
            await next(context);
            return;
        }

        GrabTokenCheck tokenCheck = context.InstanceServices.GetRequiredService<GrabTokenCheck>();
        string? authorization = httpContext.Request.Headers.Authorization;
        AccessDecision decision = await tokenCheck.CheckAsync(authorization);
        if (decision.IsAllowed)
        {
            await next(context);
            return;
        }

        httpContext.Response.Headers[HeaderNames.WWWAuthenticate] = decision.Challenge;
        context.GetInvocationResult().Value = Refusal(decision);
    }

    /// <summary>
    /// A 403 token is valid but lacks the scope; a 401 has no usable token.
    /// </summary>
    private static ObjectResult Refusal(AccessDecision decision)
    {
        string title = "The request needs a valid Grab access token.";
        if (decision.StatusCode == StatusCodes.Status403Forbidden)
        {
            title = "The access token doesn't allow sending orders.";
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
