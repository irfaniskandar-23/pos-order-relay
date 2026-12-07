using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using OrderPlane.Functions.Core.Ingest;
using OrderPlane.Functions.Extensions;

namespace OrderPlane.Functions.Functions.Ingest;

/// <summary>
/// Where a platform sends its orders. A 200 means the order is saved (ADR-0003 §2).
/// </summary>
public sealed class WebhookFunction(IngestService ingestService)
{
    /// <summary>
    /// The token middleware uses it to check this function only (ADR-0022 §1).
    /// </summary>
    public const string Name = "webhook";

    [Function(Name)]
    public async Task<IActionResult> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "webhooks/{platform}/orders")] HttpRequest request,
        string platform,
        CancellationToken cancellationToken)
    {
        string rawBody = await request.ReadRawBodyAsync(cancellationToken);
        IngestOutcome outcome = await ingestService.IngestAsync(platform, rawBody, cancellationToken);

        if (outcome == IngestOutcome.UnknownPlatform)
        {
            return Problem(StatusCodes.Status404NotFound, "No platform has that name.");
        }

        if (outcome == IngestOutcome.Unreadable)
        {
            return Problem(StatusCodes.Status400BadRequest, "The order can't be read.");
        }

        return new OkResult();
    }

    private static ObjectResult Problem(int statusCode, string title)
    {
        ProblemDetails problem = new()
        {
            Status = statusCode,
            Title = title,
        };

        ObjectResult result = new(problem);
        result.StatusCode = statusCode;
        return result;
    }
}
