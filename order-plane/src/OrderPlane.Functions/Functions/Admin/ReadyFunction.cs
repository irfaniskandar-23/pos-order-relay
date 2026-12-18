using AdminApi;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using OrderPlane.Functions.Core.Admin;
using OrderPlane.Functions.Models.Admin;

namespace OrderPlane.Functions.Functions.Admin;

/// <summary>
/// <c>/health/ready</c>, behind the admin door: the demo script's warm-up (ADR-0008, ADR-0022 §4).
/// </summary>
public sealed class ReadyFunction(ReadyService readyService)
{
    public const string Name = RerunFunction.NamePrefix + "ready";

    [Function(Name)]
    public async Task<IActionResult> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = AdminRoutes.Ready)] HttpRequest request,
        CancellationToken cancellationToken)
    {
        bool ready = await readyService.IsReadyAsync(cancellationToken);
        if (!ready)
        {
            ReadyResponseDto notReady = new("not ready");
            return new ObjectResult(notReady) { StatusCode = StatusCodes.Status503ServiceUnavailable };
        }

        ReadyResponseDto answer = new("ready");
        return new OkObjectResult(answer);
    }
}
