using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OrderPlane.Functions.Data;

// One POS customer, or merchant (data-model.md, dbo.PosCustomers).
public sealed class PosCustomer
{
    public int Id { get; set; }

    // The POS's customer number. It names the customer's POS key in Key Vault, PosKeys--1042.
    public int PosCustomerId { get; set; }

    public required string Name { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class PosCustomerTable : IEntityTypeConfiguration<PosCustomer>
{
    public void Configure(EntityTypeBuilder<PosCustomer> entity)
    {
        entity.ToTable("PosCustomers");
        entity.HasKey(customer => customer.Id).HasName("PK_PosCustomers");
        entity.HasAlternateKey(customer => customer.PosCustomerId).HasName("UQ_PosCustomers_PosCustomerId");

        entity.Property(customer => customer.Name).HasColumnType("nvarchar(200)");
        entity.RowTimestamps(customer => customer.CreatedAt, customer => customer.UpdatedAt);
    }
}
