using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpsPortal.Api.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class CreateAuditEntries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.CreateTable(
                name: "AuditEntries",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    UserRole = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    ActionType = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Platform = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    PlatformOrderId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Outcome = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    OutcomeReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RerunNumber = table.Column<short>(type: "smallint", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", precision: 3, nullable: false, defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')")
                        .Annotation("Relational:DefaultConstraintName", "DF_AuditEntries_CreatedAt")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditEntries", x => x.Id);
                    table.CheckConstraint("CK_AuditEntries_ActionType", "ActionType IN ('RERUN')");
                    table.CheckConstraint("CK_AuditEntries_CreatedAt_Utc", "DATEPART(TZOFFSET, CreatedAt) = 0");
                    table.CheckConstraint("CK_AuditEntries_Outcome", "(Outcome = 'QUEUED' AND RerunNumber IS NOT NULL) OR (Outcome IN ('SKIPPED','FAILED') AND RerunNumber IS NULL AND OutcomeReason IS NOT NULL)");
                    table.CheckConstraint("CK_AuditEntries_RerunNumber", "RerunNumber >= 1");
                    table.CheckConstraint("CK_AuditEntries_UserRole", "UserRole IN ('ADMIN','SUPPORT')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEntries_PlatformOrderId_Platform",
                schema: "dbo",
                table: "AuditEntries",
                columns: new[] { "PlatformOrderId", "Platform" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuditEntries",
                schema: "dbo");
        }
    }
}
