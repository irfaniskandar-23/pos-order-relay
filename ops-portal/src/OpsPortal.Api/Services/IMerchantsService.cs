using OpsPortal.Api.Models;

namespace OpsPortal.Api.Services;

public interface IMerchantsService
{
    Task<MerchantsDto> GetAsync(CancellationToken cancellationToken);
}
