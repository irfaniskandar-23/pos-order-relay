namespace OrderPlane.Functions.Adapters.Sql.Tables;

/// <summary>
/// One payload a platform sent for an order. Insert-only.
/// </summary>
public sealed class OrderVersion
{
    public long Id { get; set; }

    public long OrderId { get; set; }

    public short Version { get; set; }

    public bool IsEdit { get; set; }

    public string RawPayload { get; set; } = "";

    public byte[] PayloadHash { get; set; } = [];

    public DateTimeOffset CreatedAt { get; set; }
}
