using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using Aspire.Hosting.Testing;
using GrabOrders;
using Microsoft.Data.SqlClient;
using PosApi;
using Xunit;

/// <summary>
/// An order goes from Grab's webhook through the queue to the mock POS, and ends with one result (ADR-0003 §6–7, S1).
/// </summary>
public class ProcessorTests(RunningSystem system)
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

    /// <summary>
    /// Long enough for a forced timeout (3 s locally) and a cold first message.
    /// </summary>
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task A_new_order_reaches_the_pos_and_is_completed()
    {
        string storeId = await TestStores.AddAsync(system.App, Ct);
        string orderId = NewOrderId();

        await SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, GrabOrderSamples.Tea(1)));
        OrderResult result = await WaitForResultAsync(orderId);

        Assert.Equal("COMPLETED", result.Status);
        Assert.Null(result.ReasonCode);
        Assert.NotNull(result.PosOrderId);
        Assert.Equal("ANSWERED", result.PosCall);
        PosOrderDto inPos = await FindInPosAsync(orderId);
        Assert.Equal(result.PosOrderId, inPos.PosOrderId);
    }

    /// <summary>
    /// S4: an edit updates the POS order it already made, under the same number.
    /// </summary>
    [Fact]
    public async Task An_edit_updates_the_completed_pos_order()
    {
        string storeId = await TestStores.AddAsync(system.App, Ct);
        string orderId = NewOrderId();
        await SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, GrabOrderSamples.Tea(1)));
        OrderResult first = await WaitForResultAsync(orderId);
        Assert.Equal("COMPLETED", first.Status);

        await SendAsync(GrabOrderSamples.Edit(orderId, storeId, GrabOrderSamples.Tea(3)));
        OrderResult edited = await WaitForResultAsync(orderId);

        Assert.Equal("COMPLETED", edited.Status);
        Assert.Equal((short)2, edited.SyncedVersion);
        Assert.Equal(first.PosOrderId, edited.PosOrderId);
        PosOrderDto inPos = await FindInPosAsync(orderId);
        Assert.Equal(first.PosOrderId, inPos.PosOrderId);
        PosOrderLineDto line = Assert.Single(inPos.Lines);
        Assert.Equal(3, line.Quantity);
    }

    /// <summary>
    /// ADR-0003 action item 3: the POS saved a create without answering; the edit's 409 path leaves it holding the edit.
    /// </summary>
    [Fact]
    public async Task A_pos_that_saved_without_answering_gets_the_edit()
    {
        string storeId = await TestStores.AddAsync(system.App, Ct);
        string orderId = NewOrderId();
        SampleItem slow = new("ZZTMO1", 1, 100, "", false);
        await SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, slow));
        OrderResult timedOut = await WaitForResultAsync(orderId);
        Assert.Equal("TIMEOUT", timedOut.ReasonCode);

        await SendAsync(GrabOrderSamples.Edit(orderId, storeId, GrabOrderSamples.Tea(2)));
        OrderResult edited = await WaitForResultAsync(orderId);

        Assert.Equal("COMPLETED", edited.Status);
        Assert.Null(edited.ReasonCode);
        Assert.Equal("ALREADY_IN_POS", edited.ResultReasonCode);
        PosOrderDto inPos = await FindInPosAsync(orderId);
        Assert.Equal(edited.PosOrderId, inPos.PosOrderId);
        PosOrderLineDto line = Assert.Single(inPos.Lines);
        Assert.Equal(GrabOrderSamples.TeaCode, line.ItemCode);
        Assert.Equal(2, line.Quantity);
    }

    /// <summary>
    /// The edit waits out version 1's lease, then syncs; a resent webhook row may add an EDIT row (ADR-0003 §6).
    /// </summary>
    [Fact]
    public async Task An_edit_that_meets_a_held_lease_waits_its_turn()
    {
        string storeId = await TestStores.AddAsync(system.App, Ct);
        string orderId = NewOrderId();
        SampleItem slow = new("ZZTMO1", 1, 100, "", false);
        await SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, slow));
        await WaitForLeaseAsync(orderId);

        await SendAsync(GrabOrderSamples.Edit(orderId, storeId, GrabOrderSamples.Tea(2)));
        OrderResult edited = await WaitForResultAsync(orderId);

        Assert.Equal("COMPLETED", edited.Status);
        Assert.Equal((short)2, edited.SyncedVersion);
        Assert.Equal("ALREADY_IN_POS", edited.ResultReasonCode);
        PosOrderDto inPos = await FindInPosAsync(orderId);
        PosOrderLineDto line = Assert.Single(inPos.Lines);
        Assert.Equal(GrabOrderSamples.TeaCode, line.ItemCode);
        Assert.Equal(2, line.Quantity);
        IReadOnlyList<OutboxRow> edits = [.. (await ReadOutboxAsync(orderId)).Where(IsEdit)];
        Assert.True(edits.Count >= 2, $"Expected the webhook's EDIT and a reschedule, found {edits.Count}.");
        Assert.Contains(edits, IsRescheduled);
    }

    [Fact]
    public async Task A_pos_error_is_parked()
    {
        string storeId = await TestStores.AddAsync(system.App, Ct);
        string orderId = NewOrderId();
        SampleItem failing = new("ZZERR1", 1, 100, "", false);

        await SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, failing));
        OrderResult result = await WaitForResultAsync(orderId);

        Assert.Equal("RETRY_SCHEDULED", result.Status);
        Assert.Equal("POS_ERROR", result.ReasonCode);
        Assert.Equal("ANSWERED", result.PosCall);
        Assert.Equal((short)500, result.PosStatusCode);
    }

    [Fact]
    public async Task A_pos_timeout_is_parked()
    {
        string storeId = await TestStores.AddAsync(system.App, Ct);
        string orderId = NewOrderId();
        SampleItem slow = new("ZZTMO1", 1, 100, "", false);

        await SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, slow));
        OrderResult result = await WaitForResultAsync(orderId);

        Assert.Equal("RETRY_SCHEDULED", result.Status);
        Assert.Equal("TIMEOUT", result.ReasonCode);
        Assert.Equal("NO_ANSWER", result.PosCall);
    }

    [Fact]
    public async Task An_unknown_store_needs_setup()
    {
        string orderId = NewOrderId();
        string unknownStore = $"T-{Guid.NewGuid():N}";

        await SendAsync(GrabOrderSamples.NewOrder(orderId, unknownStore, GrabOrderSamples.Tea(1)));
        OrderResult result = await WaitForResultAsync(orderId);

        Assert.Equal("REQUIRE_SETUP", result.Status);
        Assert.Equal("STORE_NOT_SET_UP", result.ReasonCode);
        Assert.Equal("NOT_CALLED", result.PosCall);
    }

    [Fact]
    public async Task An_order_with_add_ons_is_rejected()
    {
        string storeId = await TestStores.AddAsync(system.App, Ct);
        string orderId = NewOrderId();
        SampleItem withAddOn = GrabOrderSamples.Tea(1) with { HasAddOn = true };

        await SendAsync(GrabOrderSamples.NewOrder(orderId, storeId, withAddOn));
        OrderResult result = await WaitForResultAsync(orderId);

        Assert.Equal("REJECTED", result.Status);
        Assert.Equal("MAPPING_FAILED", result.ReasonCode);
        Assert.Equal("NOT_CALLED", result.PosCall);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string NewOrderId()
    {
        return Guid.NewGuid().ToString("N");
    }

    private async Task SendAsync(string body)
    {
        string token = await GetTokenAsync();
        using HttpRequestMessage request = new(HttpMethod.Post, GrabWebhook);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using HttpClient http = system.App.CreateHttpClient("order-plane");
        using HttpResponseMessage response = await http.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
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

    /// <summary>
    /// The processor runs on its own, so the test polls until the order has moved past the queue.
    /// </summary>
    private async Task<OrderResult> WaitForResultAsync(string orderId)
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
    /// The first run has claimed the order, so the next message for it meets a held lease.
    /// </summary>
    private async Task WaitForLeaseAsync(string orderId)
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

    private async Task<bool> IsLeasedAsync(string orderId)
    {
        await using SqlConnection connection = await OpenRelayAsync();
        await using SqlCommand command = new(LeaseQuery, connection);
        command.Parameters.AddWithValue("@orderId", orderId);
        object? lease = await command.ExecuteScalarAsync(Ct);

        return lease is not null && lease is not DBNull;
    }

    private async Task<IReadOnlyList<OutboxRow>> ReadOutboxAsync(string orderId)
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

    private async Task<SqlConnection> OpenRelayAsync()
    {
        string? connectionString = await system.App.GetConnectionStringAsync("relay", Ct);
        SqlConnection connection = new(connectionString);
        await connection.OpenAsync(Ct);
        return connection;
    }

    private static bool IsEdit(OutboxRow row)
    {
        return row.ProcessingType == "EDIT";
    }

    /// <summary>
    /// The webhook's row is due at once; the reschedule's waits for the lease (12 s locally).
    /// </summary>
    private static bool IsRescheduled(OutboxRow row)
    {
        return row.ScheduledAt >= row.CreatedAt.AddSeconds(5);
    }

    private static bool HasMovedOn(OrderResult? result)
    {
        if (result is null)
        {
            return false;
        }

        return result.Status != "RECEIVED" && result.Status != "QUEUED";
    }

    private async Task<OrderResult?> ReadResultAsync(string orderId)
    {
        string? connectionString = await system.App.GetConnectionStringAsync("relay", Ct);

        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(Ct);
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

    private async Task<PosOrderDto> FindInPosAsync(string orderId)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, $"/orders/{orderId}");
        request.Headers.Add(PosHeaders.ApiKey, system.PosKey);

        using HttpClient http = system.App.CreateHttpClient("mock-pos");
        using HttpResponseMessage response = await http.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        PosOrderDto? order = await response.Content.ReadFromJsonAsync<PosOrderDto>(Ct);
        return order!;
    }

    private sealed record OrderResult(
        string Status,

        string? ReasonCode,

        int? PosOrderId,

        string? PosCall,

        short? PosStatusCode,

        short? SyncedVersion,

        string? ResultReasonCode
    );

    private sealed record OutboxRow(
        string ProcessingType,

        DateTimeOffset ScheduledAt,

        DateTimeOffset CreatedAt
    );

    private sealed record TokenResponseDto(
        [property: JsonPropertyName("access_token")]
        string AccessToken
    );
}
