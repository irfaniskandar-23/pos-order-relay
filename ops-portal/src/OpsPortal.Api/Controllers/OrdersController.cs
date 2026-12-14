using Microsoft.AspNetCore.Mvc;
using OpsPortal.Api.Models;
using OpsPortal.Api.Services;
using Platforms;

namespace OpsPortal.Api.Controllers;

[ApiController]
[Route("api/orders")]
public sealed class OrdersController(IOrdersService orders, IOrderPanelService panel) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<OrdersDto>> Get([FromQuery] OrdersRequestDto request, CancellationToken cancellationToken)
    {
        OrdersDto page = await orders.GetAsync(request, cancellationToken);
        return page;
    }

    [HttpGet("{platform}/{platformOrderId}")]
    [ProducesResponseType<OrderPanelDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<ActionResult<OrderPanelDto>> GetOne(string platform, string platformOrderId, CancellationToken cancellationToken)
    {
        if (!PlatformCodes.TryParse(platform, out _))
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Platform name not found", detail: $"'{platform}' platform does not exist");
        }

        OrderPanelDto? order = await panel.GetAsync(platform, platformOrderId, cancellationToken);
        if (order is null)
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Order not found", detail: $"No {platform} order has the ID {platformOrderId}.");
        }

        return order;
    }
}
