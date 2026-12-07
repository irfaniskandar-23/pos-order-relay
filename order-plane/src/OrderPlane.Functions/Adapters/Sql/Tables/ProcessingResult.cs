using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Core.Rules;

namespace OrderPlane.Functions.Adapters.Sql.Tables;

/// <summary>
/// One processor run that reached a result. Insert-only.
/// </summary>
public sealed class ProcessingResult
{
    public long Id { get; set; }

    public long OrderId { get; set; }

    public short Version { get; set; }

    public PosCall PosCall { get; set; }

    public short? PosHttpResponseStatusCode { get; set; }

    public string? IdempotencyKey { get; set; }

    public int? PosCallDurationMs { get; set; }

    public OrderStatus ResultStatus { get; set; }

    public string? ReasonCode { get; set; }

    public short? AttemptNumber { get; set; }

    public string? ErrorDetail { get; set; }

    public string? TraceId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
