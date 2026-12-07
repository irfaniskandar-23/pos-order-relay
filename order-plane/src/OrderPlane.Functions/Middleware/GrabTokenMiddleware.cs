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
    private const string Bearer = "Bearer";
    private const string GrabScope = "food.partner_api";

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

        httpContext.Response.Headers[HeaderNames.WWWAuthenticate] = Challenge(decision);
        context.GetInvocationResult().Value = Refusal(decision);
    }

    /// <summary>
    /// No token gets a bare challenge; a refused token gets its error code, and a missing scope names the one needed.
    /// </summary>
    private static string Challenge(AccessDecision decision)
    {
        if (decision.Error is null)
        {
            return Bearer;
        }

        if (decision == AccessDecision.InsufficientScope)
        {
            return $"{Bearer} error=\"{decision.Error}\", scope=\"{GrabScope}\"";
        }

        return $"{Bearer} error=\"{decision.Error}\"";
    }

    private static ObjectResult Refusal(AccessDecision decision)
    {
        ProblemDetails problem = new()
        {
            Status = decision.StatusCode,
            Title = "The request needs a valid Grab access token.",
        };

        ObjectResult result = new(problem);
        result.StatusCode = decision.StatusCode;
        return result;
    }
}
