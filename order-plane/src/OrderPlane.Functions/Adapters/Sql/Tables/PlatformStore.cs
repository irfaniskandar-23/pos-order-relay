namespace OrderPlane.Functions.Adapters.Sql.Tables;

/// <summary>
/// One store as one platform knows it, linked to its POS store.
/// </summary>
public sealed class PlatformStore
{
    public int Id { get; set; }

    public string Platform { get; set; } = "";

    public string PlatformStoreId { get; set; } = "";

    public Guid PosStoreId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
