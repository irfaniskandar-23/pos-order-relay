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
        SELECT o.Status, o.ReasonCode, o.PosOrderId, r.PosCall, r.PosHttpResponseStatusCode
        FROM dbo.Orders o
        OUTER APPLY (
            SELECT TOP 1 PosCall, PosHttpResponseStatusCode FROM dbo.ProcessingResults
            WHERE OrderId = o.Id ORDER BY Id DESC
        ) r
        WHERE o.PlatformOrderId = @orderId AND o.Platform = 'grab'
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
            ReadOrNull<short?>(reader, 4));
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

        short? PosStatusCode
    );

    private sealed record TokenResponseDto(
        [property: JsonPropertyName("access_token")]
        string AccessToken
    );
}
