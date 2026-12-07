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
                name: "Orders",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Platform = table.Column<string>(type: "varchar(20)", nullable: false),
                    PlatformOrderId = table.Column<string>(type: "varchar(64)", nullable: false),
                    PlatformShortOrderNumber = table.Column<string>(type: "varchar(32)", nullable: true),
                    PlatformStoreId = table.Column<string>(type: "varchar(64)", nullable: false),
                    PosCustomerId = table.Column<int>(type: "int", nullable: true),
                    PosStoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PosOrderId = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "varchar(20)", nullable: false),
                    ReasonCode = table.Column<string>(type: "varchar(50)", nullable: true),
                    StatusChangedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false, defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')")
                        .Annotation("Relational:DefaultConstraintName", "DF_Orders_StatusChangedAt"),
                    AttemptCount = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)0)
                        .Annotation("Relational:DefaultConstraintName", "DF_Orders_AttemptCount"),
                    NextTryAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: true),
                    LeaseExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: true),
                    RerunCount = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)0)
                        .Annotation("Relational:DefaultConstraintName", "DF_Orders_RerunCount"),
                    SyncedVersion = table.Column<short>(type: "smallint", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false, defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')")
                        .Annotation("Relational:DefaultConstraintName", "DF_Orders_CreatedAt")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Orders", x => x.Id);
                    table.UniqueConstraint("UQ_Orders_PlatformOrderId_Platform", x => new { x.PlatformOrderId, x.Platform });
                    table.CheckConstraint("CK_Orders_AttemptCount", "AttemptCount >= 0");
                    table.CheckConstraint("CK_Orders_Completed", "Status <> 'COMPLETED' OR (SyncedVersion IS NOT NULL AND PosOrderId IS NOT NULL)");
                    table.CheckConstraint("CK_Orders_CreatedAt_Utc", "DATEPART(TZOFFSET, CreatedAt) = 0");
                    table.CheckConstraint("CK_Orders_LeaseExpiresAt_Utc", "DATEPART(TZOFFSET, LeaseExpiresAt) = 0");
                    table.CheckConstraint("CK_Orders_NextTryAt", "       (Status =  'RETRY_SCHEDULED' AND NextTryAt IS NOT NULL)\n    OR (Status <> 'RETRY_SCHEDULED' AND NextTryAt IS NULL)");
                    table.CheckConstraint("CK_Orders_NextTryAt_Utc", "DATEPART(TZOFFSET, NextTryAt) = 0");
                    table.CheckConstraint("CK_Orders_PosStore", "       (PosStoreId IS NULL     AND PosCustomerId IS NULL)\n    OR (PosStoreId IS NOT NULL AND PosCustomerId IS NOT NULL)");
                    table.CheckConstraint("CK_Orders_ReasonCode", "       (Status IN ('RETRY_SCHEDULED','REJECTED','REQUIRE_SETUP','FAILED') AND ReasonCode IS NOT NULL)\n    OR (Status IN ('RECEIVED','QUEUED','COMPLETED')                    AND ReasonCode IS NULL)");
                    table.CheckConstraint("CK_Orders_RerunCount", "RerunCount >= 0");
                    table.CheckConstraint("CK_Orders_Status", "Status IN\n        ('RECEIVED','QUEUED','RETRY_SCHEDULED','COMPLETED','REJECTED','REQUIRE_SETUP','FAILED')");
                    table.CheckConstraint("CK_Orders_StatusChangedAt_Utc", "DATEPART(TZOFFSET, StatusChangedAt) = 0");
                    table.ForeignKey(
                        name: "FK_Orders_PosCustomers_PosCustomerId",
                        column: x => x.PosCustomerId,
                        principalSchema: "dbo",
                        principalTable: "PosCustomers",
                        principalColumn: "PosCustomerId");
                    table.ForeignKey(
                        name: "FK_Orders_PosStores_PosStoreId",
                        column: x => x.PosStoreId,
                        principalSchema: "dbo",
                        principalTable: "PosStores",
                        principalColumn: "PosStoreId");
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

            migrationBuilder.CreateTable(
                name: "OrderVersions",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    Version = table.Column<short>(type: "smallint", nullable: false),
                    IsEdit = table.Column<bool>(type: "bit", nullable: false),
                    RawPayload = table.Column<string>(type: "varchar(max)", nullable: false, collation: "Latin1_General_100_CI_AS_SC_UTF8"),
                    PayloadHash = table.Column<byte[]>(type: "binary(32)", nullable: false, computedColumnSql: "CAST(HASHBYTES('SHA2_256', RawPayload) AS binary(32))", stored: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false, defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')")
                        .Annotation("Relational:DefaultConstraintName", "DF_OrderVersions_CreatedAt")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderVersions", x => x.Id);
                    table.UniqueConstraint("UQ_OrderVersions_OrderId_PayloadHash", x => new { x.OrderId, x.PayloadHash });
                    table.UniqueConstraint("UQ_OrderVersions_OrderId_Version", x => new { x.OrderId, x.Version });
                    table.CheckConstraint("CK_OrderVersions_CreatedAt_Utc", "DATEPART(TZOFFSET, CreatedAt) = 0");
                    table.CheckConstraint("CK_OrderVersions_IsEdit", "Version = 1 OR IsEdit = 1");
                    table.CheckConstraint("CK_OrderVersions_Version", "Version >= 1");
                    table.ForeignKey(
                        name: "FK_OrderVersions_Orders_OrderId",
                        column: x => x.OrderId,
                        principalSchema: "dbo",
                        principalTable: "Orders",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "OutboxMessages",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1000, 1"),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    ProcessingType = table.Column<string>(type: "varchar(20)", nullable: false),
                    Body = table.Column<string>(type: "varchar(1000)", nullable: false),
                    ScheduledAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false, defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')")
                        .Annotation("Relational:DefaultConstraintName", "DF_OutboxMessages_ScheduledAt"),
                    TraceParent = table.Column<string>(type: "char(55)", nullable: true),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: true),
                    SendFailureCount = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)0)
                        .Annotation("Relational:DefaultConstraintName", "DF_OutboxMessages_SendFailureCount"),
                    LastSendError = table.Column<string>(type: "nvarchar(1000)", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false, defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')")
                        .Annotation("Relational:DefaultConstraintName", "DF_OutboxMessages_CreatedAt")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutboxMessages", x => x.Id);
                    table.CheckConstraint("CK_OutboxMessages_Body", "ISJSON(Body) = 1 AND JSON_VALUE(Body, '$.processingType') = ProcessingType");
                    table.CheckConstraint("CK_OutboxMessages_CreatedAt_Utc", "DATEPART(TZOFFSET, CreatedAt) = 0");
                    table.CheckConstraint("CK_OutboxMessages_ProcessingType", "ProcessingType IN\n        ('NEW_ORDER','EDIT','RETRY','RERUN','SETUP_RELEASE','REQUEUE','HEALTH_CHECK')");
                    table.CheckConstraint("CK_OutboxMessages_ScheduledAt_Utc", "DATEPART(TZOFFSET, ScheduledAt) = 0");
                    table.CheckConstraint("CK_OutboxMessages_SendFailureCount", "SendFailureCount >= 0");
                    table.CheckConstraint("CK_OutboxMessages_SubmittedAt_Utc", "DATEPART(TZOFFSET, SubmittedAt) = 0");
                    table.ForeignKey(
                        name: "FK_OutboxMessages_Orders_OrderId",
                        column: x => x.OrderId,
                        principalSchema: "dbo",
                        principalTable: "Orders",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ProcessingResults",
                schema: "dbo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<long>(type: "bigint", nullable: false),
                    Version = table.Column<short>(type: "smallint", nullable: false),
                    PosCall = table.Column<string>(type: "varchar(20)", nullable: false),
                    PosHttpResponseStatusCode = table.Column<short>(type: "smallint", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "varchar(128)", nullable: true),
                    PosCallDurationMs = table.Column<int>(type: "int", nullable: true),
                    ResultStatus = table.Column<string>(type: "varchar(20)", nullable: false),
                    ReasonCode = table.Column<string>(type: "varchar(50)", nullable: true),
                    AttemptNumber = table.Column<short>(type: "smallint", nullable: true),
                    ErrorDetail = table.Column<string>(type: "nvarchar(2000)", nullable: true),
                    TraceId = table.Column<string>(type: "char(32)", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false, defaultValueSql: "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')")
                        .Annotation("Relational:DefaultConstraintName", "DF_ProcessingResults_CreatedAt")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProcessingResults", x => x.Id);
                    table.CheckConstraint("CK_ProcessingResults_AttemptNumber", "AttemptNumber >= 1");
                    table.CheckConstraint("CK_ProcessingResults_CreatedAt_Utc", "DATEPART(TZOFFSET, CreatedAt) = 0");
                    table.CheckConstraint("CK_ProcessingResults_PosCall", "       (PosCall = 'NOT_CALLED' AND PosHttpResponseStatusCode IS NULL     AND IdempotencyKey IS NULL\n                               AND PosCallDurationMs IS NULL             AND AttemptNumber IS NULL)\n    OR (PosCall = 'NO_ANSWER'  AND PosHttpResponseStatusCode IS NULL     AND IdempotencyKey IS NOT NULL\n                               AND PosCallDurationMs IS NOT NULL)\n    OR (PosCall = 'ANSWERED'   AND PosHttpResponseStatusCode IS NOT NULL AND IdempotencyKey IS NOT NULL\n                               AND PosCallDurationMs IS NOT NULL)");
                    table.CheckConstraint("CK_ProcessingResults_PosCallDurationMs", "PosCallDurationMs >= 0");
                    table.CheckConstraint("CK_ProcessingResults_PosHttpResponseStatusCode", "PosHttpResponseStatusCode BETWEEN 100 AND 599");
                    table.CheckConstraint("CK_ProcessingResults_ReasonCode", "ResultStatus = 'COMPLETED' OR ReasonCode IS NOT NULL");
                    table.CheckConstraint("CK_ProcessingResults_ResultStatus", "ResultStatus IN\n        ('COMPLETED','RETRY_SCHEDULED','REJECTED','REQUIRE_SETUP','FAILED')");
                    table.ForeignKey(
                        name: "FK_ProcessingResults_OrderVersions_OrderId_Version",
                        columns: x => new { x.OrderId, x.Version },
                        principalSchema: "dbo",
                        principalTable: "OrderVersions",
                        principalColumns: new[] { "OrderId", "Version" });
                    table.ForeignKey(
                        name: "FK_ProcessingResults_Orders_OrderId",
                        column: x => x.OrderId,
                        principalSchema: "dbo",
                        principalTable: "Orders",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_CreatedAt",
                schema: "dbo",
                table: "Orders",
                column: "CreatedAt")
                .Annotation("SqlServer:Include", new[] { "Status", "ReasonCode", "StatusChangedAt", "NextTryAt", "Platform", "PlatformStoreId", "PosCustomerId", "PosStoreId" });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_InFlight",
                schema: "dbo",
                table: "Orders",
                columns: new[] { "Status", "StatusChangedAt" },
                filter: "Status IN ('RECEIVED','QUEUED','RETRY_SCHEDULED')")
                .Annotation("SqlServer:Include", new[] { "NextTryAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_PlatformShortOrderNumber",
                schema: "dbo",
                table: "Orders",
                columns: new[] { "PlatformShortOrderNumber", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_RequireSetup",
                schema: "dbo",
                table: "Orders",
                columns: new[] { "Platform", "PlatformStoreId" },
                filter: "Status = 'REQUIRE_SETUP'")
                .Annotation("SqlServer:Include", new[] { "PosCustomerId", "PosStoreId" });

            migrationBuilder.CreateIndex(
                name: "UQ_Orders_PosOrderId_PosCustomerId",
                schema: "dbo",
                table: "Orders",
                columns: new[] { "PosOrderId", "PosCustomerId" },
                unique: true,
                filter: "PosOrderId IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_OrderId",
                schema: "dbo",
                table: "OutboxMessages",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_Unsent",
                schema: "dbo",
                table: "OutboxMessages",
                column: "Id",
                filter: "SubmittedAt IS NULL");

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

            migrationBuilder.CreateIndex(
                name: "IX_ProcessingResults_OrderId",
                schema: "dbo",
                table: "ProcessingResults",
                column: "OrderId");

            // EF can't write NOT NULL on a computed column, so it's re-created as the data model defines it.
            migrationBuilder.Sql("ALTER TABLE dbo.OrderVersions DROP CONSTRAINT UQ_OrderVersions_OrderId_PayloadHash;");
            migrationBuilder.Sql("ALTER TABLE dbo.OrderVersions DROP COLUMN PayloadHash;");
            migrationBuilder.Sql("ALTER TABLE dbo.OrderVersions ADD PayloadHash AS CAST(HASHBYTES('SHA2_256', RawPayload) AS binary(32)) PERSISTED NOT NULL;");
            migrationBuilder.Sql("ALTER TABLE dbo.OrderVersions ADD CONSTRAINT UQ_OrderVersions_OrderId_PayloadHash UNIQUE (OrderId, PayloadHash);");

            // Payloads live on their own pages, so queries that don't read them stay fast.
            migrationBuilder.Sql("EXEC sys.sp_tableoption 'dbo.OrderVersions', 'large value types out of row', 1;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OutboxMessages",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "PlatformStores",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "PosStoreBreakers",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "ProcessingResults",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "OrderVersions",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Orders",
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
