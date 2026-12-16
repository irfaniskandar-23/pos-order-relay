using System.Text.Json;
using System.Text.Json.Nodes;
using ErrorCatalog;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OpsPortal.Api.Middleware;
using OpsPortal.Api.Models;
using OpsPortal.Api.Repositories;

namespace OpsPortal.Api.Services;

/// <summary>One order's story: who it is, why it stopped, and its timeline (PRD OPS-5), masked by role (ADR-0014 §5).</summary>
public sealed class OrderPanelService(
    IRelayRepository repository,
    IAuditRepository audit,
    TimeProvider timeProvider,
    IOptions<PortalSettings> settings,
    Catalog catalog,
    Masker masker,
    SignedInUser signedInUser) : IOrderPanelService
{
    private const string VersionReceived = "VERSION_RECEIVED";

    private const string MessageQueued = "MESSAGE_QUEUED";

    private const string NotCalled = "NOT_CALLED";

    public async Task<OrderPanelDto?> GetAsync(string platform, string platformOrderId, CancellationToken cancellationToken)
    {
        OrderKeyTag.AddToCurrentSpan(platform, platformOrderId);
        PortalSettings portal = settings.Value;
        DateTimeOffset now = timeProvider.GetUtcNow();
        var lookup = new OrderLookup(platform, platformOrderId, now, portal.QueuedStuckMargin, portal.RetryStuckMargin);

        OrderListRow? order = await repository.GetOrderAsync(lookup, cancellationToken);
        if (order is null)
        {
            return null;
        }

        IReadOnlyList<OrderTimelineEvent> events = await repository.GetOrderTimelineAsync(order.OrderId, cancellationToken);
        IReadOnlyList<OrderPayload> payloads = await repository.GetOrderPayloadsAsync(order.OrderId, cancellationToken);
        Dictionary<short, string> payloadsByVersion = PayloadsByVersion(payloads);
        bool masked = MustMask(signedInUser.User);
        var shown = new ShownData(order.Platform, payloadsByVersion, masked);
        var timeline = events
            .OrderBy(item => item.EventAt)
            .ThenBy(EventRank)
            .ThenBy(item => item.SourceId)
            .Select(item => ToEvent(item, shown))
            .ToList();

        IReadOnlyList<RerunEntryDto> reruns = await RerunsOfAsync(order, cancellationToken);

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
            order.SyncedVersion,
            order.RerunCount,
            ReasonOf(order.ReasonCode),
            shown.Masked,
            timeline,
            reruns);
    }

    /// <summary>The ops database is read only for re-run orders, so viewing orders rarely wakes it (ADR-0014 §6).</summary>
    private async Task<IReadOnlyList<RerunEntryDto>> RerunsOfAsync(OrderListRow order, CancellationToken cancellationToken)
    {
        if (order.RerunCount == 0)
        {
            return [];
        }

        IReadOnlyList<AuditEntry> entries = await audit.GetOrderEntriesAsync(order.Platform, order.PlatformOrderId, cancellationToken);
        var reruns = entries
            .Select(entry => new RerunEntryDto(entry.CreatedAt, entry.Outcome, entry.RerunNumber, entry.OutcomeReason))
            .ToList();

        return reruns;
    }

    /// <summary>Only Admin sees personal data; any other role, even one added later, gets it masked (ADR-0014 §5).</summary>
    private static bool MustMask(PortalUser user)
    {
        return user.Role != PortalRoles.Admin;
    }

    private static Dictionary<short, string> PayloadsByVersion(IReadOnlyList<OrderPayload> payloads)
    {
        var byVersion = new Dictionary<short, string>();
        foreach (OrderPayload payload in payloads)
        {
            byVersion[payload.Version] = payload.RawPayload;
        }

        return byVersion;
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

        return ReasonWords.For(catalog, reasonCode);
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

    private OrderEventDto ToEvent(OrderTimelineEvent item, ShownData shown)
    {
        if (item.EventType == VersionReceived)
        {
            JsonNode? payload = PayloadOf(item.Version, shown);
            return new OrderEventDto(item.EventAt, "received", item.Version, item.IsEdit, null, null, null, null, null, null, null, payload, null);
        }

        if (item.EventType == MessageQueued)
        {
            return new OrderEventDto(item.EventAt, "queued", null, null, item.ProcessingType, null, null, null, null, null, null, null, null);
        }

        string? reasonTitle = ReasonTitleOf(item.ReasonCode);
        string? rawError = ErrorOf(item.ErrorDetail, shown);
        if (item.PosCall == NotCalled)
        {
            return new OrderEventDto(item.EventAt, "stopped", item.Version, null, null, null, null, null, item.ResultStatus, item.ReasonCode, reasonTitle, null, rawError);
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
            reasonTitle,
            null,
            rawError);
    }

    private JsonNode? PayloadOf(short? version, ShownData shown)
    {
        if (version is null)
        {
            return null;
        }

        if (!shown.Payloads.TryGetValue(version.Value, out string? rawPayload))
        {
            return null;
        }

        if (shown.Masked)
        {
            return masker.MaskPayload(shown.Platform, rawPayload);
        }

        return AsJson(rawPayload);
    }

    /// <summary>The POS's error text has no known shape, so it's masked whole (ADR-0014 §5).</summary>
    private string? ErrorOf(string? errorDetail, ShownData shown)
    {
        if (errorDetail is null)
        {
            return null;
        }

        if (shown.Masked)
        {
            return masker.MaskText(errorDetail);
        }

        return errorDetail;
    }

    /// <summary>A payload that isn't JSON is shown as its text, so an admin still sees exactly what came.</summary>
    private static JsonNode AsJson(string rawPayload)
    {
        try
        {
            var payload = JsonNode.Parse(rawPayload);
            if (payload is null)
            {
                return JsonValue.Create(rawPayload);
            }

            return payload;
        }
        catch (JsonException)
        {
            return JsonValue.Create(rawPayload);
        }
    }

    /// <summary>What one request may see: the order's platform, its payloads, and whether to mask them.</summary>
    private sealed record ShownData(
        string Platform,

        Dictionary<short, string> Payloads,

        bool Masked
    );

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
