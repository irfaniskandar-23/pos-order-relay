using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrderPlane.Functions.Adapters.Sql.Migrations
{
    /// <inheritdoc />
    public partial class AddOpsSystemStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("CREATE SCHEMA ops AUTHORIZATION dbo;");

            migrationBuilder.Sql("""
                CREATE VIEW ops.SystemStatus
                WITH SCHEMABINDING
                AS
                SELECT  (SELECT MAX(o.CreatedAt) FROM dbo.Orders o)                                AS LastOrderReceivedAt,
                        (SELECT TOP (1) r.CreatedAt FROM dbo.ProcessingResults r ORDER BY r.Id DESC) AS LastOrderProcessedAt,
                        (SELECT COUNT(*) FROM dbo.PosStoreBreakers b WHERE b.IsOpen = 1)           AS StoresWithPosDown;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW ops.SystemStatus;");

            migrationBuilder.Sql("DROP SCHEMA ops;");
        }
    }
}
