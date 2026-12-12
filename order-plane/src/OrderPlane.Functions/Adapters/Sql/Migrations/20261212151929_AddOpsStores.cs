using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrderPlane.Functions.Adapters.Sql.Migrations
{
    /// <inheritdoc />
    public partial class AddOpsStores : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE VIEW ops.Stores
                WITH SCHEMABINDING
                AS
                SELECT  c.PosCustomerId, c.Name AS MerchantName, s.PosStoreId, s.Name AS StoreName
                FROM    dbo.PosStores s
                JOIN    dbo.PosCustomers c ON c.PosCustomerId = s.PosCustomerId;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW ops.Stores;");
        }
    }
}
