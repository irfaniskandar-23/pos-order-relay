using OpsPortal.Api.Models;

namespace OpsPortal.Api.Services;

public interface IRerunService
{
    /// <summary>Every order matching one re-runnable status and one cause, with the cause's catalog words (PRD RUN-2).</summary>
    Task<RerunSelection> GetSelectionAsync(OrdersRequestDto filters, CancellationToken cancellationToken);

    /// <summary>Re-runs the confirmed orders and audits each one; the audit is written even when the call fails (PRD RUN-3).</summary>
    Task<RerunReportDto> RerunAsync(RerunOrdersRequestDto request, CancellationToken cancellationToken);
}
