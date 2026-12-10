namespace MockPos;

/// <summary>
/// Turns the demo's failure modes on and off, with no screens (DEMO-2, M2 design).
/// </summary>
public static class SwitchEndpoints
{
    public static WebApplication MapSwitches(this WebApplication app)
    {
        app.MapGet("/switches", List);
        app.MapPut("/switches/{name}", Set);
        return app;
    }

    private static IResult List(FailureSwitches switches)
    {
        return TypedResults.Ok(switches.List());
    }

    private static IResult Set(string name, SwitchRequestDto request, FailureSwitches switches, ILogger<FailureSwitches> logger)
    {
        if (!FailureSwitches.Exists(name))
        {
            return TypedResults.NotFound();
        }

        switches.Set(name, request.On, request.PosCustomerId);
        logger.LogWarning("Switch {Name} turned {State} for customer {PosCustomerId}.", name, request.On, request.PosCustomerId);
        return TypedResults.Ok(switches.List());
    }
}
