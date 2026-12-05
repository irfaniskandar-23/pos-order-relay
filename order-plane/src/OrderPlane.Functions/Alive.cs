using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

namespace OrderPlane.Functions;

// The alive check (ADR-0025 §7). The web apps get /alive from ServiceDefaults, but a Function App doesn't
// run ASP.NET Core's routing, so it answers with a function of its own, in the same shape.
public class Alive
{
    // Anonymous, like the web apps' /alive: it shows only that the app is up and which build it runs.
    [Function("alive")]
    public IActionResult Run([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "alive")] HttpRequest request) =>
        new OkObjectResult(AliveResponse.For(HealthStatus.Healthy));
}
