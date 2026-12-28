using System.Data;
using System.Text.Json;
using GrabOrders;
using Microsoft.Data.SqlClient;

namespace DemoData;

/// <summary>
/// Compares the daily orders that were sent with what the relay database holds (daily orders design).
/// </summary>
public static class OrderCheck
{
    private const string UnfinishedQuery = """
        SELECT CONCAT(sent.orderId, ' (', sent.scenario, '): expected ', sent.expectedStatus,
                      ', found ', COALESCE(o.Status, 'no order'),
                      CASE WHEN o.Status = sent.expectedStatus THEN CONCAT(' at version ', o.SyncedVersion, ' instead of ', sent.expectedVersion) END)
        FROM   OPENJSON(@orders) WITH
               (
                   orderId         varchar(64),
                   scenario        varchar(20),
                   expectedStatus  varchar(20),
                   expectedVersion smallint
               ) sent
        LEFT JOIN dbo.Orders o ON o.Platform = 'grab' AND o.PlatformOrderId = sent.orderId
        WHERE  o.Id IS NULL
           OR  o.Status <> sent.expectedStatus
           OR  (sent.expectedVersion IS NOT NULL AND (o.SyncedVersion IS NULL OR o.SyncedVersion <> sent.expectedVersion));
        """;

    /// <summary>
    /// One line for each order that is missing, unfinished, or ended in another way.
    /// </summary>
    public static async Task<IReadOnlyList<string>> FindProblemsAsync(SqlConnection connection, IReadOnlyList<SentDailyOrder> orders, CancellationToken cancellationToken)
    {
        await using SqlCommand command = new(UnfinishedQuery, connection);
        command.Parameters.Add("@orders", SqlDbType.NVarChar, -1).Value = JsonSerializer.Serialize(orders, JsonSerializerOptions.Web);

        await using SqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        List<string> problems = [];
        while (await reader.ReadAsync(cancellationToken))
        {
            problems.Add(reader.GetString(0));
        }

        return problems;
    }
}
