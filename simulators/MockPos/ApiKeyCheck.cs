using PosApi;

namespace MockPos;

/// <summary>
/// Refuses an order call with an unknown POS key, or a switch on for its customer (ADR-0022 §3, M2 design).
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

        FailureSwitches switches = context.RequestServices.GetRequiredService<FailureSwitches>();
        if (switches.IsOn(FailureSwitches.PosOutage, customerId.Value))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new PosErrorDto("The POS is down."));
            return;
        }

        if (switches.IsOn(FailureSwitches.ExpiredKey, customerId.Value))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new PosErrorDto("The POS key has expired."));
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