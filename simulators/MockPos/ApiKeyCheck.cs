using PosApi;

namespace MockPos;

/// <summary>
/// Refuses an order call without a known POS key, before its body is read (ADR-0022 §3).
/// </summary>
public static class ApiKeyCheck
{
    private const string OrdersPath = "/orders";

    private const string CustomerItem = "PosCustomerId";

    public static async Task RunAsync(HttpContext context, RequestDelegate next)
    {
        if (!context.Request.Path.StartsWithSegments(OrdersPath))
        {
            await next(context);
            return;
        }

        PosCustomers customers = context.RequestServices.GetRequiredService<PosCustomers>();
        string? apiKey = context.Request.Headers[PosHeaders.ApiKey];
        int? customerId = customers.FindCustomer(apiKey);
        if (customerId is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new PosErrorDto("The POS key is missing or unknown."));
            return;
        }

        context.Items[CustomerItem] = customerId.Value;
        await next(context);
    }

    public static int CustomerOf(HttpContext context)
    {
        return (int)context.Items[CustomerItem]!;
    }
}