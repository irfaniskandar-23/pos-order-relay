using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrderPlane.Functions.Adapters.Sql.Migrations
{
    /// <inheritdoc />
    public partial class InitialRelaySchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.CreateTable(
                name: "PosCustomers",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PosCustomerId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false, defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')")
                        .Annotation("Relational:DefaultConstraintName", "DF_PosCustomers_CreatedAt"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false, defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')")
                        .Annotation("Relational:DefaultConstraintName", "DF_PosCustomers_UpdatedAt")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosCustomers", x => x.Id);
                    table.UniqueConstraint("UQ_PosCustomers_PosCustomerId", x => x.PosCustomerId);
                    table.CheckConstraint("CK_PosCustomers_CreatedAt_Utc", "DATEPART(TZOFFSET, CreatedAt) = 0");
                    table.CheckConstraint("CK_PosCustomers_UpdatedAt_Utc", "DATEPART(TZOFFSET, UpdatedAt) = 0");
                });

            migrationBuilder.CreateTable(
                name: "PosStores",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PosStoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PosCustomerId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false, defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')")
                        .Annotation("Relational:DefaultConstraintName", "DF_PosStores_CreatedAt"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false, defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')")
                        .Annotation("Relational:DefaultConstraintName", "DF_PosStores_UpdatedAt")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosStores", x => x.Id);
                    table.UniqueConstraint("UQ_PosStores_PosStoreId", x => x.PosStoreId);
                    table.CheckConstraint("CK_PosStores_CreatedAt_Utc", "DATEPART(TZOFFSET, CreatedAt) = 0");
                    table.CheckConstraint("CK_PosStores_UpdatedAt_Utc", "DATEPART(TZOFFSET, UpdatedAt) = 0");
                    table.ForeignKey(
                        name: "FK_PosStores_PosCustomers_PosCustomerId",
                        column: x => x.PosCustomerId,
                        principalSchema: "dbo",
                        principalTable: "PosCustomers",
                        principalColumn: "PosCustomerId");
                });

            migrationBuilder.CreateTable(
                name: "PlatformStores",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Platform = table.Column<string>(type: "varchar(20)", nullable: false),
                    PlatformStoreId = table.Column<string>(type: "varchar(64)", nullable: false),
                    PosStoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false, defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')")
                        .Annotation("Relational:DefaultConstraintName", "DF_PlatformStores_CreatedAt"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false, defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')")
                        .Annotation("Relational:DefaultConstraintName", "DF_PlatformStores_UpdatedAt")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformStores", x => x.Id);
                    table.UniqueConstraint("UQ_PlatformStores_Platform_PlatformStoreId", x => new { x.Platform, x.PlatformStoreId });
                    table.CheckConstraint("CK_PlatformStores_CreatedAt_Utc", "DATEPART(TZOFFSET, CreatedAt) = 0");
                    table.CheckConstraint("CK_PlatformStores_UpdatedAt_Utc", "DATEPART(TZOFFSET, UpdatedAt) = 0");
                    table.ForeignKey(
                        name: "FK_PlatformStores_PosStores_PosStoreId",
                        column: x => x.PosStoreId,
                        principalSchema: "dbo",
                        principalTable: "PosStores",
                        principalColumn: "PosStoreId");
                });

            migrationBuilder.CreateTable(
                name: "PosStoreBreakers",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PosStoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsOpen = table.Column<bool>(type: "bit", nullable: false, defaultValue: false)
                        .Annotation("Relational:DefaultConstraintName", "DF_PosStoreBreakers_IsOpen"),
                    ConsecutiveFailureCount = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)0)
                        .Annotation("Relational:DefaultConstraintName", "DF_PosStoreBreakers_ConsecutiveFailureCount"),
                    OpenedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: true),
                    NextHealthCheckAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false, defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')")
                        .Annotation("Relational:DefaultConstraintName", "DF_PosStoreBreakers_CreatedAt"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false, defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')")
                        .Annotation("Relational:DefaultConstraintName", "DF_PosStoreBreakers_UpdatedAt")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PosStoreBreakers", x => x.Id);
                    table.UniqueConstraint("UQ_PosStoreBreakers_PosStoreId", x => x.PosStoreId);
                    table.CheckConstraint("CK_PosStoreBreakers_ConsecutiveFailureCount", "ConsecutiveFailureCount >= 0");
                    table.CheckConstraint("CK_PosStoreBreakers_CreatedAt_Utc", "DATEPART(TZOFFSET, CreatedAt) = 0");
                    table.CheckConstraint("CK_PosStoreBreakers_IsOpen", "       (IsOpen = 1 AND OpenedAt IS NOT NULL AND NextHealthCheckAt IS NOT NULL)\n    OR (IsOpen = 0 AND OpenedAt IS NULL     AND NextHealthCheckAt IS NULL)");
                    table.CheckConstraint("CK_PosStoreBreakers_NextHealthCheckAt_Utc", "DATEPART(TZOFFSET, NextHealthCheckAt) = 0");
                    table.CheckConstraint("CK_PosStoreBreakers_OpenedAt_Utc", "DATEPART(TZOFFSET, OpenedAt) = 0");
                    table.CheckConstraint("CK_PosStoreBreakers_UpdatedAt_Utc", "DATEPART(TZOFFSET, UpdatedAt) = 0");
                    table.ForeignKey(
                        name: "FK_PosStoreBreakers_PosStores_PosStoreId",
                        column: x => x.PosStoreId,
                        principalSchema: "dbo",
                        principalTable: "PosStores",
                        principalColumn: "PosStoreId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformStores_PosStoreId",
                schema: "dbo",
                table: "PlatformStores",
                column: "PosStoreId");

            migrationBuilder.CreateIndex(
                name: "IX_PosStores_PosCustomerId",
                schema: "dbo",
                table: "PosStores",
                column: "PosCustomerId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PlatformStores",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "PosStoreBreakers",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "PosStores",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "PosCustomers",
                schema: "dbo");
        }
    }
}
