using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aspire.Hosting.Testing;
using Microsoft.Data.SqlClient;
using Xunit;

/// <summary>
/// Drives M4's re-run from outside: FAILED orders planted in the relay database, the portal's routes, and its audit log.
/// </summary>
public sealed class RerunFlow(RunningSystem system)
{
    private const string Portal = "ops-portal";

    /// <summary>
    /// The browser sends it on every same-origin request; the portal refuses a change without it (ADR-0027).
    /// <see href="https://developer.mozilla.org/docs/Web/HTTP/Reference/Headers/Sec-Fetch-Site"/>
    /// </summary>
    private const string FetchSiteHeader = "Sec-Fetch-Site";

    private const string SameOrigin = "same-origin";

    /// <summary>
    /// An order the POS kept failing: three tries used, ended FAILED, never reached the POS (ADR-0003 §7).
    /// </summary>
    private const string PlantFailedOrder = """
        DECLARE @id bigint;
        INSERT dbo.Orders (Platform, PlatformOrderId, PlatformStoreId, PosStoreId, PosCustomerId, Status, ReasonCode, AttemptCount)
        VALUES ('grab', @orderId, @storeId, @posStoreId, @customerId, 'FAILED', 'POS_ERROR', 3);
        SET @id = SCOPE_IDENTITY();

        INSERT dbo.OrderVersions (OrderId, Version, IsEdit, RawPayload)
        VALUES (@id, 1, 0, @payload);
        """;

    private const string AuditQuery = """
        SELECT BatchId, UserId, Outcome, RerunNumber
        FROM dbo.AuditEntries
        WHERE Platform = 'grab' AND PlatformOrderId = @orderId
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async Task PlantFailedOrderAsync(string orderId, string storeId, Guid posStoreId, int customerId, string payload)
    {
        await using SqlConnection connection = await OpenAsync("relay");
        await using SqlCommand command = new(PlantFailedOrder, connection);
        command.Parameters.AddWithValue("@orderId", orderId);
        command.Parameters.AddWithValue("@storeId", storeId);
        command.Parameters.AddWithValue("@posStoreId", posStoreId);
        command.Parameters.AddWithValue("@customerId", customerId);
        command.Parameters.AddWithValue("@payload", payload);
        await command.ExecuteNonQueryAsync(Ct);
    }

    /// <summary>
    /// The confirmation's question: which orders a bulk re-run of one store's FAILED POS errors would take.
    /// </summary>
    public async Task<JsonElement> GetSelectionAsync(int merchant, Guid posStoreId)
    {
        string query = $"/api/orders/rerun-selection?merchant={merchant}&store={posStoreId}&status=FAILED&cause=POS_ERROR";
        using HttpClient http = system.App.CreateHttpClient(Portal);
        using HttpResponseMessage response = await http.GetAsync(query, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    /// <summary>
    /// The admin's confirmation: re-runs exactly the orders the selection fixed.
    /// </summary>
    public async Task<JsonElement> RerunAsync(JsonElement orders)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, "/api/orders/rerun");
        request.Headers.Add(FetchSiteHeader, SameOrigin);
        request.Content = JsonContent.Create(new { orders });

        using HttpClient http = system.App.CreateHttpClient(Portal);
        using HttpResponseMessage response = await http.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    public async Task<IReadOnlyList<AuditRow>> ReadAuditAsync(string orderId)
    {
        await using SqlConnection connection = await OpenAsync("ops");
        await using SqlCommand command = new(AuditQuery, connection);
        command.Parameters.AddWithValue("@orderId", orderId);
        await using SqlDataReader reader = await command.ExecuteReaderAsync(Ct);

        List<AuditRow> rows = [];
        while (await reader.ReadAsync(Ct))
        {
            short? rerunNumber = null;
            if (!reader.IsDBNull(3))
            {
                rerunNumber = reader.GetInt16(3);
            }

            rows.Add(new AuditRow(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), rerunNumber));
        }

        return rows;
    }

    private async Task<SqlConnection> OpenAsync(string database)
    {
        string? connectionString = await system.App.GetConnectionStringAsync(database, Ct);
        SqlConnection connection = new(connectionString);
        await connection.OpenAsync(Ct);
        return connection;
    }
}

public sealed record AuditRow(
    Guid BatchId,

    string UserId,

    string Outcome,

    short? RerunNumber
);
