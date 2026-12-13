using Microsoft.AspNetCore.Mvc;
using OpsPortal.Api.Models;
using OpsPortal.Api.Services;

namespace OpsPortal.Api.Controllers;

[ApiController]
[Route("api/merchants")]
public sealed class MerchantsController(IMerchantsService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<MerchantsDto>> Get(CancellationToken cancellationToken)
    {
        MerchantsDto merchants = await service.GetAsync(cancellationToken);
        return merchants;
    }
}
