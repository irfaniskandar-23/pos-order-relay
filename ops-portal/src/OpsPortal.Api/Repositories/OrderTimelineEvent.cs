namespace OpsPortal.Api.Repositories;

/// <summary>One row of <c>ops.OrderTimeline</c>. <c>ErrorDetail</c> may hold customer data, so services mask it (ADR-0014 §5).</summary>
public sealed class OrderTimelineEvent
{
    public long OrderId { get; set; }

    public long SourceId { get; set; }

    public DateTimeOffset EventAt { get; set; }

    public string EventType { get; set; } = "";

    public short? Version { get; set; }

    public bool? IsEdit { get; set; }

    public string? ProcessingType { get; set; }

    public string? PosCall { get; set; }

    public short? PosHttpResponseStatusCode { get; set; }

    public string? ResultStatus { get; set; }

    public string? ReasonCode { get; set; }

    public short? AttemptNumber { get; set; }

    public int? PosCallDurationMs { get; set; }

    public string? ErrorDetail { get; set; }
}
