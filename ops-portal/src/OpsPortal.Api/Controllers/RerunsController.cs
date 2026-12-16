using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OpsPortal.Api.Clients;
using OpsPortal.Api.Middleware;
using OpsPortal.Api.Models;
using OpsPortal.Api.Services;

namespace OpsPortal.Api.Controllers;

/// <summary>Admin re-runs: a bulk selection, and the confirmed re-run (PRD RUN-1, RUN-2).</summary>
[ApiController]
[Route("api/orders")]
[Authorize(Roles = PortalRoles.Admin)]
public sealed class RerunsController(IRerunService reruns) : ControllerBase
{
    [HttpGet("rerun-selection")]
    [ProducesResponseType<RerunSelectionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<ActionResult<RerunSelectionDto>> GetRerunSelection([FromQuery] OrdersRequestDto filters, CancellationToken cancellationToken)
    {
        RerunSelection result = await reruns.GetSelectionAsync(filters, cancellationToken);
        if (result.Selection is null)
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "These orders can't be re-run together", detail: result.Problem);
        }

        return result.Selection;
    }

    [HttpPost("rerun")]
    [ProducesResponseType<RerunReportDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway, "application/problem+json")]
    public async Task<ActionResult<RerunReportDto>> Rerun(RerunOrdersRequestDto request, CancellationToken cancellationToken)
    {
        try
        {
            RerunReportDto report = await reruns.RerunAsync(request, cancellationToken);
            return report;
        }
        catch (OrderPlaneCallFailedException)
        {
            return Problem(statusCode: StatusCodes.Status502BadGateway, title: "The re-run didn't reach the order plane", detail: "Check the orders before trying again: some may have been queued.");
        }
    }
}
