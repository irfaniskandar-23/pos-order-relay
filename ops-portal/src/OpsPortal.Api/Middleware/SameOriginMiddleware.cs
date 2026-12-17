namespace OpsPortal.Api.Middleware;

/// <summary>
/// Refuses a state-changing <c>/api</c> request that our own page didn't send: CSRF layer 3 (ADR-0023 §1).
/// <see href="https://developer.mozilla.org/docs/Web/HTTP/Reference/Headers/Sec-Fetch-Site"/>
/// </summary>
public sealed class SameOriginMiddleware(RequestDelegate next)
{
    private const string FetchSiteHeader = "Sec-Fetch-Site";
    private const string SameOrigin = "same-origin";
    private const string ApiPath = "/api";

    public async Task InvokeAsync(HttpContext context)
    {
        if (!ChangesState(context.Request) || IsSameOrigin(context.Request))
        {
            await next(context);
            return;
        }

        IResult refusal = Results.Problem(statusCode: StatusCodes.Status403Forbidden, title: "This request must come from the ops portal's own page.");
        await refusal.ExecuteAsync(context);
    }

    private static bool ChangesState(HttpRequest request)
    {
        bool isApi = request.Path.StartsWithSegments(ApiPath, StringComparison.OrdinalIgnoreCase);
        bool isSafe = HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method);
        return isApi && !isSafe;
    }

    /// <summary>A missing header is refused too: browsers always send it, and pages can't change it.</summary>
    private static bool IsSameOrigin(HttpRequest request)
    {
        string? fetchSite = request.Headers[FetchSiteHeader];
        return fetchSite == SameOrigin;
    }
}
