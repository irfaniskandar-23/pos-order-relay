using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OrderPlane.Functions.Adapters.Sql.Tables;

/// <summary>
/// <c>dbo.PosCustomers</c>, as in the data model.
/// </summary>
public sealed class PosCustomerConfiguration : IEntityTypeConfiguration<PosCustomer>
{
    private const string Table = "PosCustomers";

    public void Configure(EntityTypeBuilder<PosCustomer> row)
    {
        row.ToTable(Table, AddChecks);
        row.HasKey(customer => customer.Id).HasName("PK_PosCustomers");
        row.HasAlternateKey(customer => customer.PosCustomerId).HasName("UQ_PosCustomers_PosCustomerId");

        row.Property(customer => customer.Name).HasColumnType("nvarchar(200)");
        row.Property(customer => customer.CreatedAt).HasColumnType(TimeColumns.Type).HasDefaultValueSql(TimeColumns.Now, "DF_PosCustomers_CreatedAt");
        row.Property(customer => customer.UpdatedAt).HasColumnType(TimeColumns.Type).HasDefaultValueSql(TimeColumns.Now, "DF_PosCustomers_UpdatedAt");
    }

    private static void AddChecks(TableBuilder<PosCustomer> table)
    {
        table.HasUtcCheck(Table, "CreatedAt");
        table.HasUtcCheck(Table, "UpdatedAt");
    }
}
