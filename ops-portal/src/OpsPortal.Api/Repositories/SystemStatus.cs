namespace OpsPortal.Api.Repositories;

/// <summary>The one row of <c>ops.SystemStatus</c>.</summary>
public sealed class SystemStatus
{
    public DateTimeOffset? LastOrderReceivedAt { get; set; }

    public DateTimeOffset? LastOrderProcessedAt { get; set; }

    public int StoresWithPosDown { get; set; }
}
