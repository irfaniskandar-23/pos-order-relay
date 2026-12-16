using Microsoft.AspNetCore.Mvc;
using OpsPortal.Api.Models;
using OpsPortal.Api.Services;

namespace OpsPortal.Api.Controllers;

[ApiController]
[Route("api/reasons")]
public sealed class ReasonsController(IReasonsService service) : ControllerBase
{
    [HttpGet]
    public ActionResult<ReasonsDto> Get()
    {
        ReasonsDto reasons = service.Get();
        return reasons;
    }
}
