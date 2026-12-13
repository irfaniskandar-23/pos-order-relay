using Microsoft.AspNetCore.Mvc;
using OpsPortal.Api.Models;
using OpsPortal.Api.Services;

namespace OpsPortal.Api.Controllers;

[ApiController]
[Route("api/orders")]
public sealed class OrdersController(IOrdersService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<OrdersDto>> Get([FromQuery] OrdersRequestDto request, CancellationToken cancellationToken)
    {
        OrdersDto orders = await service.GetAsync(request, cancellationToken);
        return orders;
    }
}
