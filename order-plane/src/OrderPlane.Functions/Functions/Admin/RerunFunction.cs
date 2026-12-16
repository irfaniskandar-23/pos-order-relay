using AdminApi;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using OrderPlane.Functions.Core.Admin;
using OrderPlane.Functions.Extensions;

namespace OrderPlane.Functions.Functions.Admin;

/// <summary>
/// Re-runs a list of failed orders for the ops portal or the owner's laptop (PRD ORD-5, ADR-0014 §4).
/// </summary>
public sealed class RerunFunction(RerunService rerunService)
{
    /// <summary>
    /// The admin token middleware checks every function whose name starts with this (ADR-0022 §4).
    /// </summary>
    public const string NamePrefix = "ops-";

    public const string Name = NamePrefix + "rerun";

    private const int MaxIdLength = 64;

    [Function(Name)]
    public async Task<IActionResult> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = AdminRoutes.Rerun)] HttpRequest request,
        CancellationToken cancellationToken)
    {
        RerunRequestDto body = await request.ReadJsonBodyAsync<RerunRequestDto>(cancellationToken);
        string? problem = ProblemWith(body);
        if (problem is not null)
        {
            return BadRequest(problem);
        }

        var targets = body.Orders
            .Select(order => new RerunTarget(order.Platform, order.PlatformOrderId))
            .ToList();

        IReadOnlyList<RerunResult> results = await rerunService.RerunAsync(targets, cancellationToken);

        var replies = results
            .Select(ToDto)
            .ToList();

        return new OkObjectResult(new RerunResponseDto(replies));
    }

    private static string? ProblemWith(RerunRequestDto body)
    {
        if (body.Orders is null || body.Orders.Count == 0)
        {
            return "Name at least one order.";
        }

        if (body.Orders.Count > AdminRoutes.RerunBatchLimit)
        {
            return $"Re-run at most {AdminRoutes.RerunBatchLimit} orders at a time.";
        }

        foreach (OrderRefDto order in body.Orders)
        {
            if (string.IsNullOrWhiteSpace(order.Platform) || string.IsNullOrWhiteSpace(order.PlatformOrderId) || order.PlatformOrderId.Length > MaxIdLength)
            {
                return "Each order needs its platform and its platform's order ID.";
            }
        }

        return null;
    }

    private static RerunResultDto ToDto(RerunResult result)
    {
        string outcome = RerunOutcomes.Skipped;
        if (result.IsQueued)
        {
            outcome = RerunOutcomes.Queued;
        }

        return new RerunResultDto(result.Order.Platform, result.Order.PlatformOrderId, outcome, result.RerunNumber, result.Reason);
    }

    private static ObjectResult BadRequest(string title)
    {
        ProblemDetails problem = new()
        {
            Status = StatusCodes.Status400BadRequest,
            Title = title,
        };

        ObjectResult result = new(problem);
        result.StatusCode = StatusCodes.Status400BadRequest;
        return result;
    }
}
