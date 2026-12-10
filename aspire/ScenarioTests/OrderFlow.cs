using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using Aspire.Hosting.Testing;
using Microsoft.Data.SqlClient;
using PosApi;
using Xunit;

/// <summary>
/// Sends Grab orders to the running system and reads what became of them, for the scenario tests.
/// </summary>
public sealed class OrderFlow(RunningSystem system)
{
    private const string GrabWebhook = "/webhooks/grab/orders";

    private const string ResultQuery = """
        SELECT o.Status, o.ReasonCode, o.PosOrderId, r.PosCall, r.PosHttpResponseStatusCode, o.SyncedVersion, r.ReasonCode
        FROM dbo.Orders o
        OUTER APPLY (
            SELECT TOP 1 PosCall, PosHttpResponseStatusCode, ReasonCode FROM dbo.ProcessingResults
            WHERE OrderId = o.Id ORDER BY Id DESC
        ) r
        WHERE o.PlatformOrderId = @orderId AND o.Platform = 'grab'
        """;

    private const string LeaseQuery = """
        SELECT LeaseExpiresAt FROM dbo.Orders
        WHERE PlatformOrderId = @orderId AND Platform = 'grab'
        """;

    private const string OutboxQuery = """
        SELECT m.ProcessingType, m.ScheduledAt, m.CreatedAt
        FROM dbo.OutboxMessages m
        JOIN dbo.Orders o ON o.Id = m.OrderId
        WHERE o.PlatformOrderId = @orderId AND o.Platform = 'grab'
        ORDER BY m.Id
        """;

    private const string CountsQuery = """
        SELECT
            (SELECT COUNT(*) FROM dbo.OrderVersions v WHERE v.OrderId = o.Id),
            (SELECT COUNT(*) FROM dbo.OutboxMessages m WHERE m.OrderId = o.Id),
            (SELECT COUNT(*) FROM dbo.ProcessingResults r WHERE r.OrderId = o.Id)
        FROM dbo.Orders o
        WHERE o.PlatformOrderId = @orderId AND o.Platform = 'grab'
        """;

    /// <summary>
    /// Long enough for a forced timeout (3 s locally) and a cold first message.
    /// </summary>
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static string NewOrderId()
    {
        return Guid.NewGuid().ToString("N");
    }

    /// <summary>
    /// Sends one webhook and returns how long the reply took, the token fetched beforehand (S1).
    /// </summary>
    public async Task<TimeSpan> SendAsync(string body)
    {
        string token = await GetTokenAsync();
        using HttpRequestMessage request = new(HttpMethod.Post, GrabWebhook);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using HttpClient http = system.App.CreateHttpClient("order-plane");

        var timer = Stopwatch.StartNew();
        using HttpResponseMessage response = await http.SendAsync(request, Ct);
        timer.Stop();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return timer.Elapsed;
    }

    /// <summary>
    /// The processor runs on its own, so the test polls until the order has moved past the queue.
    /// </summary>
    public async Task<OrderResult> WaitForResultAsync(string orderId)
    {
        DateTimeOffset giveUpAt = DateTimeOffset.UtcNow + _patience;
        OrderResult? result = await ReadResultAsync(orderId);
        while (!HasMovedOn(result) && DateTimeOffset.UtcNow < giveUpAt)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
            result = await ReadResultAsync(orderId);
        }

        Assert.True(HasMovedOn(result), $"Order {orderId} was still {result?.Status} after {_patience.TotalSeconds} s.");
        return result!;
    }

    /// <summary>
    /// Waits until the order is completed at this version, so an older completion can't pass for it.
    /// </summary>
    public async Task<OrderResult> WaitForVersionAsync(string orderId, short version)
    {
        DateTimeOffset giveUpAt = DateTimeOffset.UtcNow + _patience;
        OrderResult? result = await ReadResultAsync(orderId);
        while (!IsCompletedAt(result, version) && DateTimeOffset.UtcNow < giveUpAt)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
            result = await ReadResultAsync(orderId);
        }

        Assert.True(IsCompletedAt(result, version), $"Order {orderId} was {result?.Status} at version {result?.SyncedVersion}, not completed at {version}.");
        return result!;
    }

    /// <summary>
    /// The first run has claimed the order, so the next message for it meets a held lease.
    /// </summary>
    public async Task WaitForLeaseAsync(string orderId)
    {
        DateTimeOffset giveUpAt = DateTimeOffset.UtcNow + _patience;
        bool leased = await IsLeasedAsync(orderId);
        while (!leased && DateTimeOffset.UtcNow < giveUpAt)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);
            leased = await IsLeasedAsync(orderId);
        }

        Assert.True(leased, $"Order {orderId} was never claimed after {_patience.TotalSeconds} s.");
    }

    public async Task<IReadOnlyList<OutboxRow>> ReadOutboxAsync(string orderId)
    {
        await using SqlConnection connection = await OpenRelayAsync();
        await using SqlCommand command = new(OutboxQuery, connection);
        command.Parameters.AddWithValue("@orderId", orderId);
        await using SqlDataReader reader = await command.ExecuteReaderAsync(Ct);

        List<OutboxRow> rows = [];
        while (await reader.ReadAsync(Ct))
        {
            rows.Add(new OutboxRow(reader.GetString(0), reader.GetDateTimeOffset(1), reader.GetDateTimeOffset(2)));
        }

        return rows;
    }

    /// <summary>
    /// The order's versions, outbox rows and results: a duplicate that got through adds to one of them.
    /// </summary>
    public async Task<OrderCounts> CountAsync(string orderId)
    {
        await using SqlConnection connection = await OpenRelayAsync();
        await using SqlCommand command = new(CountsQuery, connection);
        command.Parameters.AddWithValue("@orderId", orderId);
        await using SqlDataReader reader = await command.ExecuteReaderAsync(Ct);

        Assert.True(await reader.ReadAsync(Ct), $"Order {orderId} isn't stored.");
        return new OrderCounts(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2));
    }

    /// <summary>
    /// Waits for one status, past the parked ones on the way, with the patience the recovery needs.
    /// </summary>
    public async Task<OrderResult> WaitForStatusAsync(string orderId, string status, TimeSpan patience)
    {
        DateTimeOffset giveUpAt = DateTimeOffset.UtcNow + patience;
        OrderResult? result = await ReadResultAsync(orderId);
        while (result?.Status != status && DateTimeOffset.UtcNow < giveUpAt)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
            result = await ReadResultAsync(orderId);
        }

        Assert.True(result?.Status == status, $"Order {orderId} was {result?.Status} ({result?.ReasonCode}), not {status}, after {patience.TotalSeconds} s.");
        return result!;
    }

    public async Task<OrderResult?> ReadAsync(string orderId)
    {
        return await ReadResultAsync(orderId);
    }

    public async Task<PosOrderDto> FindInPosAsync(string orderId)
    {
        return await FindInPosAsync(orderId, TestStores.DemoCustomer);
    }

    public async Task<PosOrderDto> FindInPosAsync(string orderId, int customerId)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, $"/orders/{orderId}");
        request.Headers.Add(PosHeaders.ApiKey, system.PosKeyOf(customerId));

        using HttpClient http = system.App.CreateHttpClient("mock-pos");
        using HttpResponseMessage response = await http.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        PosOrderDto? order = await response.Content.ReadFromJsonAsync<PosOrderDto>(Ct);
        return order!;
    }

    private async Task<string> GetTokenAsync()
    {
        Dictionary<string, string> body = new()
        {
            ["client_id"] = system.ClientId,
            ["client_secret"] = system.ClientSecret,
            ["grant_type"] = "client_credentials",
            ["scope"] = "food.partner_api",
        };

        using HttpClient http = system.App.CreateHttpClient("order-plane");
        using HttpResponseMessage response = await http.PostAsJsonAsync("/oauth/token", body, Ct);
        response.EnsureSuccessStatusCode();

        TokenResponseDto? answer = await response.Content.ReadFromJsonAsync<TokenResponseDto>(Ct);
        return answer!.AccessToken;
    }

    private async Task<bool> IsLeasedAsync(string orderId)
    {
        await using SqlConnection connection = await OpenRelayAsync();
        await using SqlCommand command = new(LeaseQuery, connection);
        command.Parameters.AddWithValue("@orderId", orderId);
        object? lease = await command.ExecuteScalarAsync(Ct);

        return lease is not null && lease is not DBNull;
    }

    private async Task<SqlConnection> OpenRelayAsync()
    {
        string? connectionString = await system.App.GetConnectionStringAsync("relay", Ct);
        SqlConnection connection = new(connectionString);
        await connection.OpenAsync(Ct);
        return connection;
    }

    private static bool HasMovedOn(OrderResult? result)
    {
        if (result is null)
        {
            return false;
        }

        return result.Status != "RECEIVED" && result.Status != "QUEUED";
    }

    private static bool IsCompletedAt(OrderResult? result, short version)
    {
        if (result is null)
        {
            return false;
        }

        return result.Status == "COMPLETED" && result.SyncedVersion == version;
    }

    private async Task<OrderResult?> ReadResultAsync(string orderId)
    {
        await using SqlConnection connection = await OpenRelayAsync();
        await using SqlCommand command = new(ResultQuery, connection);
        command.Parameters.AddWithValue("@orderId", orderId);
        await using SqlDataReader reader = await command.ExecuteReaderAsync(Ct);

        if (!await reader.ReadAsync(Ct))
        {
            return null;
        }

        return new OrderResult(
            reader.GetString(0),
            ReadOrNull<string>(reader, 1),
            ReadOrNull<int?>(reader, 2),
            ReadOrNull<string>(reader, 3),
            ReadOrNull<short?>(reader, 4),
            ReadOrNull<short?>(reader, 5),
            ReadOrNull<string>(reader, 6));
    }

    private static T? ReadOrNull<T>(SqlDataReader reader, int column)
    {
        if (reader.IsDBNull(column))
        {
            return default;
        }

        return (T)reader.GetValue(column);
    }

    private sealed record TokenResponseDto(
        [property: JsonPropertyName("access_token")]
        string AccessToken
    );
}

/// <summary>
/// Where an order stands, with its latest result.
/// </summary>
public sealed record OrderResult(
    string Status,

    string? ReasonCode,

    int? PosOrderId,

    string? PosCall,

    short? PosStatusCode,

    short? SyncedVersion,

    string? ResultReasonCode
);

public sealed record OutboxRow(
    string ProcessingType,

    DateTimeOffset ScheduledAt,

    DateTimeOffset CreatedAt
);

public sealed record OrderCounts(
    int Versions,

    int OutboxRows,

    int Results
);
