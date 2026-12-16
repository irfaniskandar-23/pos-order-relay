using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace OpsPortal.Api.Models;

/// <summary>One order for the order panel (order panel API spec, <c>GET /api/orders/{platform}/{platformOrderId}</c>).</summary>
public sealed record OrderPanelDto(
    string Platform,

    string PlatformOrderId,

    string? ShortNumber,

    DateTimeOffset ReceivedAt,

    OrderMerchantDto? Merchant,

    OrderStoreDto Store,

    string Status,

    bool IsStuck,

    DateTimeOffset? NextTryAt,

    int? PosOrderId,

    int TryCount,

    short? SyncedVersion,

    int RerunCount,

    OrderReasonDto? Reason,

    bool IsMasked,

    IReadOnlyList<OrderEventDto> Timeline,

    IReadOnlyList<RerunEntryDto> Reruns
);

public sealed record OrderMerchantDto(
    int MerchantId,

    string? Name
);

/// <summary>The store's name is empty until the store is set up; Grab's store ID is always there.</summary>
public sealed record OrderStoreDto(
    string? Name,

    string PlatformStoreId
);

/// <summary>The catalog's words for the order's reason (PRD CAT-1).</summary>
public sealed record OrderReasonDto(
    string Code,

    string Title,

    string Explanation,

    string WhoFixes,

    string Rerun,

    string Action
);

/// <summary>One timeline event. Fields its <c>Type</c> doesn't have are left out of the JSON (ADR-0014 §5 for masking).</summary>
public sealed record OrderEventDto(
    DateTimeOffset At,

    string Type,

    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? Version,

    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    bool? IsEdit,

    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ProcessingType,

    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? TryNumber,

    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? HttpStatus,

    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? DurationMs,

    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ResultStatus,

    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ReasonCode,

    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ReasonTitle,

    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    JsonNode? Payload,

    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? RawError
);
