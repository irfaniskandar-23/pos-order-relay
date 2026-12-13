using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrderPlane.Functions.Adapters.Sql.Migrations
{
    /// <inheritdoc />
    public partial class AddOpsOrderList : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE FUNCTION ops.OrderList (@Now datetimeoffset(3), @QueuedStuckSeconds int, @RetryStuckSeconds int)
                RETURNS TABLE
                AS RETURN
                SELECT  o.Id AS OrderId, o.Platform, o.PlatformOrderId, o.PlatformShortOrderNumber, o.PlatformStoreId, o.PosOrderId,
                        COALESCE(o.PosCustomerId, live.PosCustomerId) AS PosCustomerId,
                        c.Name                                        AS MerchantName,
                        COALESCE(o.PosStoreId, live.PosStoreId)       AS PosStoreId,
                        s.Name                                        AS StoreName,
                        o.Status, o.ReasonCode, o.AttemptCount, o.RerunCount, o.SyncedVersion,
                        o.NextTryAt, o.StatusChangedAt, o.CreatedAt,
                        CAST(CASE
                               WHEN o.Status IN ('RECEIVED','QUEUED')
                                    AND o.StatusChangedAt < DATEADD(second, -@QueuedStuckSeconds, @Now) THEN 1
                               WHEN o.Status = 'RETRY_SCHEDULED'
                                    AND o.NextTryAt       < DATEADD(second, -@RetryStuckSeconds,  @Now) THEN 1
                               ELSE 0
                             END AS bit)                              AS IsStuck
                FROM    dbo.Orders o
                OUTER APPLY (
                        SELECT ps.PosCustomerId, ps.PosStoreId
                        FROM   dbo.PlatformStores pls
                        JOIN   dbo.PosStores ps ON ps.PosStoreId = pls.PosStoreId
                        WHERE  o.PosStoreId IS NULL
                          AND  pls.Platform = o.Platform AND pls.PlatformStoreId = o.PlatformStoreId) live
                LEFT JOIN dbo.PosCustomers c ON c.PosCustomerId = COALESCE(o.PosCustomerId, live.PosCustomerId)
                LEFT JOIN dbo.PosStores    s ON s.PosStoreId    = COALESCE(o.PosStoreId,    live.PosStoreId);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION ops.OrderList;");
        }
    }
}
