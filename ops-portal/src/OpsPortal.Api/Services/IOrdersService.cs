using OpsPortal.Api.Models;

namespace OpsPortal.Api.Services;

public interface IOrdersService
{
    Task<OrdersDto> GetAsync(OrdersRequestDto request, CancellationToken cancellationToken);
}
