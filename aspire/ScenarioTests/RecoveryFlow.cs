using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aspire.Hosting.Testing;
using Azure.Messaging.ServiceBus;
using Microsoft.Data.SqlClient;
using Xunit;

/// <summary>
/// Drives the M2 recovery from outside: the mock POS's switches, the daily run, and rows planted in the database.
/// </summary>
public sealed class RecoveryFlow(RunningSystem system)
{
    private const string AlertQueue = "daily-check-alerts";

    /// <summary>
    /// Runs a timer function now, through the Functions host's admin API; locally it needs no key.
    /// <see href="https://learn.microsoft.com/azure/azure-functions/functions-manually-run-non-http"/>
    /// </summary>
    private const string RunDailyPath = "/admin/functions/DailyFunction";

    /// <summary>
    /// An order the webhook saved whose message never went out: the row a failed send leaves (ADR-0003 §5).
    /// </summary>
    private const string PlantUnsentOrder = """
        DECLARE @id bigint;
        INSERT dbo.Orders (Platform, PlatformOrderId, PlatformStoreId, Status)
        VALUES ('grab', @orderId, @storeId, 'RECEIVED');
        SET @id = SCOPE_IDENTITY();

        INSERT dbo.OrderVersions (OrderId, Version, IsEdit, RawPayload)
        VALUES (@id, 1, 0, @payload);

        INSERT dbo.OutboxMessages (OrderId, ProcessingType, Body, CreatedAt, SendFailureCount, LastSendError)
        VALUES (@id, 'NEW_ORDER', @body, DATEADD(SECOND, -30, TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')), 1, N'Planted by a scenario test.');
        """;

    /// <summary>
    /// An order the processor never picked up: queued 11 minutes ago, past the 10-minute margin.
    /// </summary>
    private const string MakeStuck = """
        UPDATE dbo.Orders
        SET Status = 'QUEUED', ReasonCode = NULL, NextTryAt = NULL,
            StatusChangedAt = DATEADD(MINUTE, -11, TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00'))
        WHERE Platform = 'grab' AND PlatformOrderId = @orderId
        """;

    private static readonly TimeSpan _alertPatience = TimeSpan.FromSeconds(60);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async Task SetSwitchAsync(string name, bool on, int customerId)
    {
        using HttpRequestMessage request = new(HttpMethod.Put, $"/switches/{name}");
        request.Headers.Add("X-Switch-Key", system.SwitchKey);
        request.Content = JsonContent.Create(new { on, posCustomerId = customerId });

        using HttpClient http = system.App.CreateHttpClient("mock-pos");
        using HttpResponseMessage response = await http.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    public async Task PlantUnsentOrderAsync(string orderId, string storeId, string payload)
    {
        string body = JsonSerializer.Serialize(new { platform = "grab", platformOrderId = orderId, platformShortOrderNumber = (string?)null, processingType = "NEW_ORDER" });

        await using SqlConnection connection = await OpenRelayAsync();
        await using SqlCommand command = new(PlantUnsentOrder, connection);
        command.Parameters.AddWithValue("@orderId", orderId);
        command.Parameters.AddWithValue("@storeId", storeId);
        command.Parameters.AddWithValue("@payload", payload);
        command.Parameters.AddWithValue("@body", body);
        await command.ExecuteNonQueryAsync(Ct);
    }

    public async Task MakeStuckAsync(string orderId)
    {
        await using SqlConnection connection = await OpenRelayAsync();
        await using SqlCommand command = new(MakeStuck, connection);
        command.Parameters.AddWithValue("@orderId", orderId);
        int changed = await command.ExecuteNonQueryAsync(Ct);
        Assert.Equal(1, changed);
    }

    public async Task RunDailyAsync()
    {
        using HttpClient http = system.App.CreateHttpClient("order-plane");
        using HttpResponseMessage response = await http.PostAsJsonAsync(RunDailyPath, new { input = "" }, Ct);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    /// <summary>
    /// Waits for an alert that counts at least this many Stuck orders; other tests' alerts may arrive too.
    /// </summary>
    public async Task<JsonElement> WaitForAlertAsync(int atLeastStuck)
    {
        string? connectionString = await system.App.GetConnectionStringAsync("servicebus", Ct);
        await using ServiceBusClient client = new(connectionString);
        await using ServiceBusReceiver receiver = client.CreateReceiver(AlertQueue);

        DateTimeOffset giveUpAt = DateTimeOffset.UtcNow + _alertPatience;
        while (DateTimeOffset.UtcNow < giveUpAt)
        {
            ServiceBusReceivedMessage? message = await receiver.ReceiveMessageAsync(TimeSpan.FromSeconds(5), Ct);
            if (message is null)
            {
                continue;
            }

            await receiver.CompleteMessageAsync(message, Ct);
            JsonElement alert = JsonDocument.Parse(message.Body.ToString()).RootElement;
            if (alert.GetProperty("stuckCount").GetInt32() >= atLeastStuck)
            {
                return alert;
            }
        }

        Assert.Fail($"No daily-check alert with at least {atLeastStuck} Stuck orders arrived in {_alertPatience.TotalSeconds} s.");
        return default;
    }

    private async Task<SqlConnection> OpenRelayAsync()
    {
        string? connectionString = await system.App.GetConnectionStringAsync("relay", Ct);
        SqlConnection connection = new(connectionString);
        await connection.OpenAsync(Ct);
        return connection;
    }
}
