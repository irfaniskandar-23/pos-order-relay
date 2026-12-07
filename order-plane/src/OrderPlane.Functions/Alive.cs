using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

namespace OrderPlane.Functions;

/// <summary>
/// The alive check (ADR-0025 §7). A Function App has no ASP.NET Core routing, so it can't use ServiceDefaults' <c>/alive</c>.
/// </summary>
public class Alive
{
    [Function("alive")]
    public IActionResult Run([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "alive")] HttpRequest request)
    {
        var response = AliveResponse.For(HealthStatus.Healthy);
        return new OkObjectResult(response);
    }
}
