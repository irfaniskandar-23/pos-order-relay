namespace OpsPortal.Api.Middleware;

/// <summary>
/// Reads who is signed in once per request, so controllers and services never read claims (ADR-0027 §1).
/// <see href="https://learn.microsoft.com/aspnet/core/fundamentals/middleware/write#per-request-middleware-dependencies"/>
/// </summary>
public sealed class SignedInUserMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, SignedInUser signedInUser)
    {
        var user = PortalUser.From(context.User);
        if (user is not null)
        {
            signedInUser.Set(user);
        }

        await next(context);
    }
}
