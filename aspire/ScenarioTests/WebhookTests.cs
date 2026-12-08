using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using Aspire.Hosting.Testing;
using GrabOrders;
using Microsoft.Data.SqlClient;
using Xunit;

/// <summary>
/// Grab sends orders to the running order plane, which saves each one once (ADR-0003 §2–3, ADR-0022 §1).
/// </summary>
public class WebhookTests(RunningSystem system)
{
    private const string GrabWebhook = "/webhooks/grab/orders";

    private const string InvalidTokenError = "error=\"invalid_token\"";

    private const string VersionsQuery = """
        SELECT COUNT(*) FROM dbo.OrderVersions v
        JOIN dbo.Orders o ON o.Id = v.OrderId
        WHERE o.PlatformOrderId = @orderId AND o.Platform = 'grab'
        """;

    private const string RawPayloadQuery = """
        SELECT v.RawPayload FROM dbo.OrderVersions v
        JOIN dbo.Orders o ON o.Id = v.OrderId
        WHERE o.PlatformOrderId = @orderId AND o.Platform = 'grab' AND v.Version = 1
        """;

    private const string OrdersQuery = """
        SELECT COUNT(*) FROM dbo.Orders
        WHERE PlatformOrderId = @orderId AND Platform = 'grab'
        """;

    private const string OutboxQuery = """
        SELECT m.Id, m.SubmittedAt, o.Status FROM dbo.OutboxMessages m
        JOIN dbo.Orders o ON o.Id = m.OrderId
        WHERE o.PlatformOrderId = @orderId AND o.Platform = 'grab'
        """;

    [Fact]
    public async Task A_new_order_is_saved_once()
    {
        string orderId = NewOrderId();
        string token = await GetTokenAsync();

        using HttpResponseMessage first = await PostAsync(GrabWebhook, GrabOrderSamples.NewOrder(orderId), token);
        using HttpResponseMessage resend = await PostAsync(GrabWebhook, GrabOrderSamples.NewOrder(orderId), token);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, resend.StatusCode);
        Assert.Equal(1, await CountAsync(OrdersQuery, orderId));
        Assert.Equal(1, await CountAsync(VersionsQuery, orderId));
    }

    [Fact]
    public async Task A_new_order_is_queued_and_its_message_sent()
    {
        string orderId = NewOrderId();
        string token = await GetTokenAsync();

        using HttpResponseMessage response = await PostAsync(GrabWebhook, GrabOrderSamples.NewOrder(orderId), token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        OutboxRow row = Assert.Single(await OutboxRowsAsync(orderId));
        Assert.True(row.Submitted);
        Assert.Equal("QUEUED", row.Status);
        Assert.Single(await OrdersQueue.FindAsync(system.App, row.Id.ToString(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_resend_sends_no_second_message()
    {
        string orderId = NewOrderId();
        string token = await GetTokenAsync();

        using HttpResponseMessage first = await PostAsync(GrabWebhook, GrabOrderSamples.NewOrder(orderId), token);
        using HttpResponseMessage resend = await PostAsync(GrabWebhook, GrabOrderSamples.NewOrder(orderId), token);

        Assert.Equal(HttpStatusCode.OK, resend.StatusCode);
        OutboxRow row = Assert.Single(await OutboxRowsAsync(orderId));
        Assert.Single(await OrdersQueue.FindAsync(system.App, row.Id.ToString(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_order_is_stored_exactly_as_sent()
    {
        string orderId = NewOrderId();
        string body = GrabOrderSamples.NewOrder(orderId);
        string token = await GetTokenAsync();

        using HttpResponseMessage response = await PostAsync(GrabWebhook, body, token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(body, await RawPayloadAsync(orderId));
    }

    [Fact]
    public async Task Bytes_that_arent_utf8_are_refused()
    {
        string token = await GetTokenAsync();
        byte[] bytes = [(byte)'{', (byte)'"', 0xFF, (byte)'"', (byte)'}'];
        ByteArrayContent content = new(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        using HttpRequestMessage request = new(HttpMethod.Post, GrabWebhook);
        request.Content = content;
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using HttpClient http = system.App.CreateHttpClient("order-plane");
        using HttpResponseMessage response = await http.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task An_edit_adds_version_2()
    {
        string orderId = NewOrderId();
        string token = await GetTokenAsync();

        using HttpResponseMessage order = await PostAsync(GrabWebhook, GrabOrderSamples.NewOrder(orderId), token);
        using HttpResponseMessage edit = await PostAsync(GrabWebhook, GrabOrderSamples.Edit(orderId, teaQuantity: 2), token);

        Assert.Equal(HttpStatusCode.OK, order.StatusCode);
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        Assert.Equal(2, await CountAsync(VersionsQuery, orderId));
    }

    [Fact]
    public async Task No_token_is_refused_with_a_bearer_challenge()
    {
        using HttpResponseMessage response = await PostAsync(GrabWebhook, GrabOrderSamples.NewOrder(NewOrderId()), token: null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        AuthenticationHeaderValue challenge = Assert.Single(response.Headers.WwwAuthenticate);
        Assert.Equal("Bearer", challenge.Scheme);
        Replies.AssertJson(response);
    }

    [Fact]
    public async Task A_bad_token_is_refused_as_invalid()
    {
        using HttpResponseMessage response = await PostAsync(GrabWebhook, GrabOrderSamples.NewOrder(NewOrderId()), "not-a-token");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        AuthenticationHeaderValue challenge = Assert.Single(response.Headers.WwwAuthenticate);
        Assert.Equal(InvalidTokenError, challenge.Parameter);
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("""{"merchantID":"1-CYNGRUNGSBCCC"}""")]
    public async Task An_unreadable_order_is_refused(string body)
    {
        string token = await GetTokenAsync();

        using HttpResponseMessage response = await PostAsync(GrabWebhook, body, token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Replies.AssertJson(response);
    }

    [Fact]
    public async Task An_unknown_platform_is_not_found()
    {
        string token = await GetTokenAsync();

        using HttpResponseMessage response = await PostAsync("/webhooks/nobody/orders", GrabOrderSamples.NewOrder(NewOrderId()), token);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Replies.AssertJson(response);
    }

    private static string NewOrderId()
    {
        return Guid.NewGuid().ToString("N");
    }

    private async Task<HttpResponseMessage> PostAsync(string path, string body, string? token)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, path);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using HttpClient http = system.App.CreateHttpClient("order-plane");
        return await http.SendAsync(request, TestContext.Current.CancellationToken);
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
        using HttpResponseMessage response = await http.PostAsJsonAsync("/oauth/token", body, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();

        TokenResponseDto? answer = await response.Content.ReadFromJsonAsync<TokenResponseDto>(TestContext.Current.CancellationToken);
        return answer!.AccessToken;
    }

    private async Task<int> CountAsync(string query, string orderId)
    {
        object? count = await ScalarAsync(query, orderId);
        return (int)count!;
    }

    private async Task<string> RawPayloadAsync(string orderId)
    {
        object? payload = await ScalarAsync(RawPayloadQuery, orderId);
        return (string)payload!;
    }

    private async Task<IReadOnlyList<OutboxRow>> OutboxRowsAsync(string orderId)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string? connectionString = await system.App.GetConnectionStringAsync("relay", ct);

        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(ct);
        await using SqlCommand command = new(OutboxQuery, connection);
        command.Parameters.AddWithValue("@orderId", orderId);
        await using SqlDataReader reader = await command.ExecuteReaderAsync(ct);

        List<OutboxRow> rows = [];
        while (await reader.ReadAsync(ct))
        {
            OutboxRow row = new(reader.GetInt64(0), !reader.IsDBNull(1), reader.GetString(2));
            rows.Add(row);
        }

        return rows;
    }

    private async Task<object?> ScalarAsync(string query, string orderId)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        string? connectionString = await system.App.GetConnectionStringAsync("relay", ct);

        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(ct);
        await using SqlCommand command = new(query, connection);
        command.Parameters.AddWithValue("@orderId", orderId);

        return await command.ExecuteScalarAsync(ct);
    }

    private sealed record OutboxRow(
        long Id,

        bool Submitted,

        string Status
    );

    private sealed record TokenResponseDto(
        [property: JsonPropertyName("access_token")]
        string AccessToken
    );
}
