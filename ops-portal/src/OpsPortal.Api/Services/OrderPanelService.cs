using System.Text.Json;
using ErrorCatalog;
using Microsoft.Extensions.Options;
using OpsPortal.Api.Models;
using OpsPortal.Api.Repositories;

namespace OpsPortal.Api.Services;

/// <summary>One order's story: who it is, why it stopped, and its timeline (PRD OPS-5).</summary>
public sealed class OrderPanelService(
    IRelayRepository repository,
    TimeProvider timeProvider,
    IOptions<PortalSettings> settings,
    Catalog catalog) : IOrderPanelService
{
    private const string VersionReceived = "VERSION_RECEIVED";

    private const string MessageQueued = "MESSAGE_QUEUED";

    private const string NotCalled = "NOT_CALLED";

    public async Task<OrderPanelDto?> GetAsync(string platform, string platformOrderId, CancellationToken cancellationToken)
    {
        PortalSettings portal = settings.Value;
        DateTimeOffset now = timeProvider.GetUtcNow();
        var lookup = new OrderLookup(platform, platformOrderId, now, portal.QueuedStuckMargin, portal.RetryStuckMargin);

        OrderListRow? order = await repository.GetOrderAsync(lookup, cancellationToken);
        if (order is null)
        {
            return null;
        }

        IReadOnlyList<OrderTimelineEvent> events = await repository.GetOrderTimelineAsync(order.OrderId, cancellationToken);
        var timeline = events
            .OrderBy(item => item.EventAt)
            .ThenBy(EventRank)
            .ThenBy(item => item.SourceId)
            .Select(ToEvent)
            .ToList();

        return new OrderPanelDto(
            order.Platform,
            order.PlatformOrderId,
            order.PlatformShortOrderNumber,
            order.CreatedAt,
            MerchantOf(order),
            new OrderStoreDto(order.StoreName, order.PlatformStoreId),
            order.Status,
            order.IsStuck,
            order.NextTryAt,
            order.PosOrderId,
            order.AttemptCount,
            order.RerunCount,
            ReasonOf(order.ReasonCode),
            timeline);
    }

    private static OrderMerchantDto? MerchantOf(OrderListRow order)
    {
        if (order.PosCustomerId is null)
        {
            return null;
        }

        return new OrderMerchantDto(order.PosCustomerId.Value, order.MerchantName);
    }

    private OrderReasonDto? ReasonOf(string? reasonCode)
    {
        if (reasonCode is null)
        {
            return null;
        }

        CatalogEntry entry = catalog.Find(reasonCode);
        string whoFixes = JsonNamingPolicy.CamelCase.ConvertName(entry.WhoFixes.ToString());
        string rerun = JsonNamingPolicy.CamelCase.ConvertName(entry.Rerun.ToString());

        return new OrderReasonDto(reasonCode, entry.Title, entry.Explanation, whoFixes, rerun, entry.Action);
    }

    /// <summary>One transaction can write a version and its message in the same millisecond, so ties keep the order they happen in.</summary>
    private static int EventRank(OrderTimelineEvent item)
    {
        if (item.EventType == VersionReceived)
        {
            return 0;
        }

        if (item.EventType == MessageQueued)
        {
            return 1;
        }

        return 2;
    }

    private OrderEventDto ToEvent(OrderTimelineEvent item)
    {
        if (item.EventType == VersionReceived)
        {
            return new OrderEventDto(item.EventAt, "received", item.Version, item.IsEdit, null, null, null, null, null, null, null);
        }

        if (item.EventType == MessageQueued)
        {
            return new OrderEventDto(item.EventAt, "queued", null, null, item.ProcessingType, null, null, null, null, null, null);
        }

        string? reasonTitle = ReasonTitleOf(item.ReasonCode);
        if (item.PosCall == NotCalled)
        {
            return new OrderEventDto(item.EventAt, "stopped", item.Version, null, null, null, null, null, item.ResultStatus, item.ReasonCode, reasonTitle);
        }

        return new OrderEventDto(
            item.EventAt,
            "try",
            item.Version,
            null,
            null,
            item.AttemptNumber,
            item.PosHttpResponseStatusCode,
            item.PosCallDurationMs,
            item.ResultStatus,
            item.ReasonCode,
            reasonTitle);
    }

    private string? ReasonTitleOf(string? reasonCode)
    {
        if (reasonCode is null)
        {
            return null;
        }

        CatalogEntry entry = catalog.Find(reasonCode);
        return entry.Title;
    }
}
