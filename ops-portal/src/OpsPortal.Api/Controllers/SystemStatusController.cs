using Microsoft.AspNetCore.Mvc;
using OpsPortal.Api.Models;
using OpsPortal.Api.Services;

namespace OpsPortal.Api.Controllers;

[ApiController]
[Route("api/system-status")]
public sealed class SystemStatusController(ISystemStatusService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<SystemStatusDto>> Get(CancellationToken cancellationToken)
    {
        SystemStatusDto status = await service.GetAsync(cancellationToken);
        return status;
    }
}
