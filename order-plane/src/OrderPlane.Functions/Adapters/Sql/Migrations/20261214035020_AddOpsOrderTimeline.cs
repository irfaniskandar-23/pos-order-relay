using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrderPlane.Functions.Adapters.Sql.Migrations
{
    /// <inheritdoc />
    public partial class AddOpsOrderTimeline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE VIEW ops.OrderTimeline
                WITH SCHEMABINDING
                AS
                SELECT  v.OrderId, v.Id AS SourceId, v.CreatedAt AS EventAt, CAST('VERSION_RECEIVED' AS varchar(20)) AS EventType,
                        v.Version, v.IsEdit,
                        CAST(NULL AS varchar(20)) AS ProcessingType, CAST(NULL AS datetimeoffset(3)) AS ScheduledAt,
                        CAST(NULL AS datetimeoffset(3)) AS SubmittedAt, CAST(NULL AS smallint) AS SendFailureCount,
                        CAST(NULL AS nvarchar(1000)) AS LastSendError,
                        CAST(NULL AS varchar(20)) AS PosCall, CAST(NULL AS smallint) AS PosHttpResponseStatusCode,
                        CAST(NULL AS varchar(20)) AS ResultStatus, CAST(NULL AS varchar(50)) AS ReasonCode,
                        CAST(NULL AS smallint) AS AttemptNumber, CAST(NULL AS int) AS PosCallDurationMs,
                        CAST(NULL AS nvarchar(2000)) AS ErrorDetail, CAST(NULL AS char(32)) AS TraceId
                FROM    dbo.OrderVersions v
                UNION ALL
                SELECT  m.OrderId, m.Id, m.CreatedAt, 'MESSAGE_QUEUED',
                        NULL, NULL,
                        m.ProcessingType, m.ScheduledAt, m.SubmittedAt, m.SendFailureCount, m.LastSendError,
                        NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL
                FROM    dbo.OutboxMessages m
                UNION ALL
                SELECT  r.OrderId, r.Id, r.CreatedAt, 'RESULT',
                        r.Version, NULL,
                        NULL, NULL, NULL, NULL, NULL,
                        r.PosCall, r.PosHttpResponseStatusCode, r.ResultStatus, r.ReasonCode,
                        r.AttemptNumber, r.PosCallDurationMs, r.ErrorDetail, r.TraceId
                FROM    dbo.ProcessingResults r;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW ops.OrderTimeline;");
        }
    }
}
