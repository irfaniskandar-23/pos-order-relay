using AdminApi;
using ErrorCatalog;
using Microsoft.Extensions.Options;
using OpsPortal.Api.Clients;
using OpsPortal.Api.Middleware;
using OpsPortal.Api.Models;
using OpsPortal.Api.Repositories;

namespace OpsPortal.Api.Services;

/// <summary>Bulk selections and confirmed re-runs, each audited per order with one batch ID (ADR-0014 §4, §6).</summary>
public sealed class RerunService(
    IRelayRepository relay,
    IAuditRepository audit,
    IOrderPlaneClient orderPlane,
    TimeProvider timeProvider,
    IOptions<PortalSettings> settings,
    Catalog catalog,
    SignedInUser signedInUser,
    ILogger<RerunService> logger) : IRerunService
{
    private const string RerunAction = "RERUN";

    private const string CallFailedReason = "The order plane didn't answer. Check the order before trying again: it may have been queued.";

    private static readonly string[] _rerunnableStatuses = ["FAILED", "REJECTED"];

    public async Task<RerunSelection> GetSelectionAsync(OrdersRequestDto filters, CancellationToken cancellationToken)
    {
        if (filters.Status.Length != 1 || !_rerunnableStatuses.Contains(filters.Status[0]) || filters.Cause.Length != 1)
        {
            return new RerunSelection(null, "Choose one status, FAILED or REJECTED, and one reason first.");
        }

        PortalSettings portal = settings.Value;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(portal.TimeZone);
        var businessDay = new BusinessDay(zone);
        DateTimeOffset countedAt = CountedAt(filters);
        PeriodEdges edges = OrderScopes.EdgesOf(filters, countedAt, businessDay);
        OrderScope scope = OrderScopes.ScopeOf(filters, countedAt, edges, portal);
        StatusFilter? status = StatusGroups.FilterFor(filters.Status);
        var filter = new OrderListFilter(scope, status, filters.Cause, null, null, 1, AdminRoutes.RerunBatchLimit);

        OrderListPage page = await relay.GetOrderListAsync(filter, cancellationToken);
        if (page.TotalCount > AdminRoutes.RerunBatchLimit)
        {
            return new RerunSelection(null, $"{page.TotalCount} orders match. Re-run at most {AdminRoutes.RerunBatchLimit} at a time: choose a shorter period.");
        }

        var orders = page.Rows
            .Select(row => new OrderKeyDto(row.Platform, row.PlatformOrderId))
            .ToList();

        OrderReasonDto cause = ReasonWords.For(catalog, filters.Cause[0]);
        return new RerunSelection(new RerunSelectionDto(orders.Count, filters.Status[0], cause, orders), null);
    }

    public async Task<RerunReportDto> RerunAsync(RerunOrdersRequestDto request, CancellationToken cancellationToken)
    {
        var batchId = Guid.NewGuid();
        var orders = request.Orders
            .Distinct()
            .ToList();

        var asked = orders
            .Select(order => new OrderRefDto(order.Platform, order.PlatformOrderId))
            .ToList();

        RerunResponseDto? response = null;
        OrderPlaneCallFailedException? failure = null;
        try
        {
            response = await orderPlane.RerunAsync(new RerunRequestDto(asked), cancellationToken);
        }
        catch (OrderPlaneCallFailedException exception)
        {
            failure = exception;
            logger.LogError(exception, "Re-run batch {BatchId} of {Count} orders didn't reach the order plane", batchId, orders.Count);
        }

        List<AuditEntry> entries = EntriesFor(batchId, orders, response);
        await WriteAuditAsync(batchId, entries, failure is not null, cancellationToken);

        if (failure is not null)
        {
            throw failure;
        }

        return ReportOf(batchId, response!);
    }

    /// <summary>A failed call is audited as <c>FAILED</c> for every order, so the log shows the attempt (PRD RUN-3).</summary>
    private List<AuditEntry> EntriesFor(Guid batchId, List<OrderKeyDto> orders, RerunResponseDto? response)
    {
        PortalUser user = signedInUser.User;
        DateTimeOffset now = timeProvider.GetUtcNow();
        List<AuditEntry> entries = [];

        if (response is null)
        {
            foreach (OrderKeyDto order in orders)
            {
                entries.Add(Entry(batchId, user, now, order.Platform, order.PlatformOrderId, RerunOutcomes.Failed, CallFailedReason, null));
            }

            return entries;
        }

        foreach (RerunResultDto result in response.Results)
        {
            short? rerunNumber = null;
            if (result.RerunNumber is not null)
            {
                rerunNumber = (short)result.RerunNumber.Value;
            }

            entries.Add(Entry(batchId, user, now, result.Platform, result.PlatformOrderId, result.Outcome, result.Reason, rerunNumber));
        }

        return entries;
    }

    private static AuditEntry Entry(Guid batchId, PortalUser user, DateTimeOffset now, string platform, string platformOrderId, string outcome, string? reason, short? rerunNumber)
    {
        return new AuditEntry
        {
            BatchId = batchId,
            UserId = user.UserId,
            UserRole = user.Role.ToUpperInvariant(),
            ActionType = RerunAction,
            Platform = platform,
            PlatformOrderId = platformOrderId,
            Outcome = outcome,
            OutcomeReason = reason,
            RerunNumber = rerunNumber,
            CreatedAt = now,
        };
    }

    /// <summary>After a re-run that reached the order plane, a failed audit write is reported, not thrown: the orders already moved.</summary>
    private async Task WriteAuditAsync(Guid batchId, List<AuditEntry> entries, bool callFailed, CancellationToken cancellationToken)
    {
        try
        {
            await audit.AddEntriesAsync(entries, cancellationToken);
        }
        catch (Exception exception) when (!callFailed)
        {
            logger.LogError(exception, "Re-run batch {BatchId} ran, but its {Count} audit entries weren't written", batchId, entries.Count);
        }
    }

    private static RerunReportDto ReportOf(Guid batchId, RerunResponseDto response)
    {
        var items = response.Results
            .Select(result => new RerunReportItemDto(result.Platform, result.PlatformOrderId, result.Outcome, result.RerunNumber, result.Reason))
            .ToList();

        int queued = items.Count(item => item.Outcome == RerunOutcomes.Queued);
        int skipped = items.Count - queued;
        return new RerunReportDto(batchId, queued, skipped, items);
    }

    private DateTimeOffset CountedAt(OrdersRequestDto filters)
    {
        if (filters.CountedAt is not null)
        {
            return filters.CountedAt.Value.ToUniversalTime();
        }

        return timeProvider.GetUtcNow();
    }
}
