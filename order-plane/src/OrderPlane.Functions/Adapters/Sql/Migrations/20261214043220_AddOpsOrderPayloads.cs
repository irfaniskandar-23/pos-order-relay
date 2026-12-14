using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrderPlane.Functions.Adapters.Sql.Migrations
{
    /// <inheritdoc />
    public partial class AddOpsOrderPayloads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE VIEW ops.OrderPayloads
                WITH SCHEMABINDING
                AS
                SELECT  v.OrderId, v.Version, v.IsEdit, v.RawPayload, v.CreatedAt
                FROM    dbo.OrderVersions v;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW ops.OrderPayloads;");
        }
    }
}
