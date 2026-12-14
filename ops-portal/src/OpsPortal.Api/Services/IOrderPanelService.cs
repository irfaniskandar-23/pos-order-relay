using OpsPortal.Api.Models;

namespace OpsPortal.Api.Services;

public interface IOrderPanelService
{
    /// <summary>The order, masked unless the person may see personal data; null when no order has this platform and ID.</summary>
    Task<OrderPanelDto?> GetAsync(string platform, string platformOrderId, CancellationToken cancellationToken);
}
