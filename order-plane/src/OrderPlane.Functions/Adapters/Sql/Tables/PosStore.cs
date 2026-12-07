namespace OrderPlane.Functions.Adapters.Sql.Tables;

/// <summary>
/// One POS store, owned by one POS customer.
/// </summary>
public sealed class PosStore
{
    public int Id { get; set; }

    public Guid PosStoreId { get; set; }

    public int PosCustomerId { get; set; }

    public string Name { get; set; } = "";

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
