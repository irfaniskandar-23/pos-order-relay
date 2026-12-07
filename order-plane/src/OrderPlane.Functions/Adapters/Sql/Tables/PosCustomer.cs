namespace OrderPlane.Functions.Adapters.Sql.Tables;

/// <summary>
/// One POS customer, or merchant.
/// </summary>
public sealed class PosCustomer
{
    public int Id { get; set; }

    public int PosCustomerId { get; set; }

    public string Name { get; set; } = "";

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
