namespace OpsPortal.Api.Repositories;

/// <summary>One row of <c>ops.OrderPayloads</c>: a payload exactly as the platform sent it, before masking.</summary>
public sealed class OrderPayload
{
    public long OrderId { get; set; }

    public short Version { get; set; }

    public bool IsEdit { get; set; }

    public string RawPayload { get; set; } = "";

    public DateTimeOffset CreatedAt { get; set; }
}
