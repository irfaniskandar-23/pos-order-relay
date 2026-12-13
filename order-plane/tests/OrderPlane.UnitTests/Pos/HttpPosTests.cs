using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using OrderPlane.Functions.Adapters.Pos;
using OrderPlane.Functions.Core.Processing;
using PosApi;
using Xunit;

namespace OrderPlane.UnitTests.Pos;

/// <summary>
/// The POS client turns every HTTP outcome into an answer, never an exception (ADR-0003 §7).
/// </summary>
public sealed class HttpPosTests
{
    private const string PosKey = "local-key";
    private const string IdempotencyKey = "grab:123-CYNKLPCVRN5:v1:r0";

    private static readonly Guid _posStoreId = Guid.Parse("d3b07384-d9a0-4f5c-8b3e-2f5c6d7e8f9a");

    private static readonly StandardOrder _order = new(
        "123-CYNKLPCVRN5",
        [new StandardOrderLine("BV001", 2, 450, "less sugar"), new StandardOrderLine("FD001", 1, 850, null)]);

    [Fact]
    public async Task A_created_order_gives_its_pos_number()
    {
        var handler = FakeHandler.Answering(HttpStatusCode.Created, """{"posOrderId":123456}""");

        PosAnswer answer = await CreateAsync(handler);

        Assert.Equal(PosCall.Answered, answer.Call);
        Assert.Equal(201, answer.StatusCode);
        Assert.Equal(123456, answer.PosOrderId);
        Assert.Null(answer.ErrorBody);
    }

    [Fact]
    public async Task A_success_without_a_pos_number_keeps_the_body()
    {
        var handler = FakeHandler.Answering(HttpStatusCode.Created, """{"something":"else"}""");

        PosAnswer answer = await CreateAsync(handler);

        Assert.Null(answer.PosOrderId);
        Assert.Equal("""{"something":"else"}""", answer.ErrorBody);
    }

    [Fact]
    public async Task An_error_keeps_its_body()
    {
        var handler = FakeHandler.Answering(HttpStatusCode.InternalServerError, """{"error":"POS is down"}""");

        PosAnswer answer = await CreateAsync(handler);

        Assert.Equal(500, answer.StatusCode);
        Assert.Null(answer.PosOrderId);
        Assert.Equal("""{"error":"POS is down"}""", answer.ErrorBody);
    }

    [Fact]
    public async Task The_request_carries_the_keys_and_the_mapped_lines()
    {
        var handler = FakeHandler.Answering(HttpStatusCode.Created, """{"posOrderId":1}""");

        await CreateAsync(handler);

        HttpRequestMessage request = handler.Requests.Single();
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/orders", request.RequestUri!.AbsolutePath);
        Assert.Equal(PosKey, request.Headers.GetValues(PosHeaders.ApiKey).Single());
        Assert.Equal(IdempotencyKey, request.Headers.GetValues(PosHeaders.IdempotencyKey).Single());

        PosOrderRequestDto sent = JsonSerializer.Deserialize<PosOrderRequestDto>(handler.Bodies.Single(), JsonSerializerOptions.Web)!;
        PosOrderLineDto[] expected = [new("BV001", 2, 450, "less sugar"), new("FD001", 1, 850, null)];
        Assert.Equal(_posStoreId.ToString(), sent.StoreId);
        Assert.Equal(_order.ExternalOrderId, sent.ExternalOrderId);
        Assert.Equal(expected, sent.Lines);
    }

    [Fact]
    public async Task No_answer_in_time_is_a_timeout()
    {
        var handler = FakeHandler.Waiting();

        PosAnswer answer = await CreateAsync(handler, TimeSpan.FromMilliseconds(100));

        Assert.Equal(PosCall.NoAnswer, answer.Call);
        Assert.True(answer.TimedOut);
        Assert.Null(answer.StatusCode);
    }

    [Theory]
    [InlineData(HttpRequestError.NameResolutionError)]
    [InlineData(HttpRequestError.ConnectionError)]
    [InlineData(HttpRequestError.SecureConnectionError)]
    public async Task A_call_that_never_connects_is_no_answer_but_not_a_timeout(HttpRequestError error)
    {
        var handler = FakeHandler.Throwing(new HttpRequestException(error, "No connection"));

        PosAnswer answer = await CreateAsync(handler);

        Assert.Equal(PosCall.NoAnswer, answer.Call);
        Assert.False(answer.TimedOut);
        Assert.True(answer.NeverConnected);
    }

    [Fact]
    public async Task A_reply_that_breaks_after_connecting_is_not_a_lost_connection()
    {
        var handler = FakeHandler.Throwing(new HttpRequestException(HttpRequestError.ResponseEnded, "Reply cut off"));

        PosAnswer answer = await CreateAsync(handler);

        Assert.Equal(PosCall.NoAnswer, answer.Call);
        Assert.False(answer.NeverConnected);
    }

    [Fact]
    public async Task A_busy_pos_says_how_long_to_wait()
    {
        var handler = FakeHandler.Answering((HttpStatusCode)429, "", response => response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(30)));

        PosAnswer answer = await CreateAsync(handler);

        Assert.Equal(429, answer.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(30), answer.RetryAfter);
        Assert.Null(answer.RetryAt);
    }

    [Fact]
    public async Task A_busy_pos_may_say_when_to_come_back()
    {
        DateTimeOffset comeBack = new(2026, 12, 8, 5, 1, 0, TimeSpan.Zero);
        var handler = FakeHandler.Answering((HttpStatusCode)429, "", response => response.Headers.RetryAfter = new RetryConditionHeaderValue(comeBack));

        PosAnswer answer = await CreateAsync(handler);

        Assert.Equal(comeBack, answer.RetryAt);
        Assert.Null(answer.RetryAfter);
    }

    [Fact]
    public async Task A_found_order_gives_its_pos_number()
    {
        var handler = FakeHandler.Answering(HttpStatusCode.OK, """{"posOrderId":123456,"externalOrderId":"123-CYNKLPCVRN5","storeId":"d3b07384-d9a0-4f5c-8b3e-2f5c6d7e8f9a","lines":[]}""");

        PosAnswer answer = await FindAsync(handler);

        Assert.Equal(PosCall.Answered, answer.Call);
        Assert.Equal(200, answer.StatusCode);
        Assert.Equal(123456, answer.PosOrderId);
    }

    [Fact]
    public async Task A_lookup_sends_the_key_but_no_idempotency_key()
    {
        var handler = FakeHandler.Answering(HttpStatusCode.OK, """{"posOrderId":1}""");

        await FindAsync(handler);

        HttpRequestMessage request = handler.Requests.Single();
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("/orders/123-CYNKLPCVRN5", request.RequestUri!.AbsolutePath);
        Assert.Equal(PosKey, request.Headers.GetValues(PosHeaders.ApiKey).Single());
        Assert.False(request.Headers.Contains(PosHeaders.IdempotencyKey));
    }

    [Fact]
    public async Task An_order_not_found_is_a_404_answer()
    {
        var handler = FakeHandler.Answering(HttpStatusCode.NotFound, "");

        PosAnswer answer = await FindAsync(handler);

        Assert.Equal(PosCall.Answered, answer.Call);
        Assert.Equal(404, answer.StatusCode);
        Assert.Null(answer.PosOrderId);
    }

    [Fact]
    public async Task An_update_puts_the_lines_to_the_pos_number()
    {
        var handler = FakeHandler.Answering(HttpStatusCode.OK, """{"posOrderId":123456}""");

        PosAnswer answer = await UpdateAsync(handler, TimeSpan.FromSeconds(10));

        HttpRequestMessage request = handler.Requests.Single();
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal("/orders/123456", request.RequestUri!.AbsolutePath);
        Assert.Equal(PosKey, request.Headers.GetValues(PosHeaders.ApiKey).Single());
        Assert.Equal(IdempotencyKey, request.Headers.GetValues(PosHeaders.IdempotencyKey).Single());
        PosOrderRequestDto sent = JsonSerializer.Deserialize<PosOrderRequestDto>(handler.Bodies.Single(), JsonSerializerOptions.Web)!;
        PosOrderLineDto[] expected = [new("BV001", 2, 450, "less sugar"), new("FD001", 1, 850, null)];
        Assert.Equal(expected, sent.Lines);
        Assert.Equal(123456, answer.PosOrderId);
    }

    [Fact]
    public async Task An_update_that_times_out_is_no_answer()
    {
        var handler = FakeHandler.Waiting();

        PosAnswer answer = await UpdateAsync(handler, TimeSpan.FromMilliseconds(100));

        Assert.Equal(PosCall.NoAnswer, answer.Call);
        Assert.True(answer.TimedOut);
    }

    private static async Task<PosAnswer> FindAsync(FakeHandler handler)
    {
        HttpPos pos = new(NewClient(handler, TimeSpan.FromSeconds(10)));

        return await pos.FindAsync(_order.ExternalOrderId, PosKey, TestContext.Current.CancellationToken);
    }

    private static async Task<PosAnswer> UpdateAsync(FakeHandler handler, TimeSpan timeout)
    {
        HttpPos pos = new(NewClient(handler, timeout));

        return await pos.UpdateAsync(_order, _posStoreId, 123456, PosKey, IdempotencyKey, TestContext.Current.CancellationToken);
    }

    private static HttpClient NewClient(FakeHandler handler, TimeSpan timeout)
    {
        return new HttpClient(handler)
        {
            BaseAddress = new Uri("http://mock-pos"),
            Timeout = timeout,
        };
    }

    private static async Task<PosAnswer> CreateAsync(FakeHandler handler)
    {
        return await CreateAsync(handler, TimeSpan.FromSeconds(10));
    }

    private static async Task<PosAnswer> CreateAsync(FakeHandler handler, TimeSpan timeout)
    {
        HttpClient client = new(handler)
        {
            BaseAddress = new Uri("http://mock-pos"),
            Timeout = timeout,
        };
        HttpPos pos = new(client);

        return await pos.CreateAsync(_order, _posStoreId, PosKey, IdempotencyKey, TestContext.Current.CancellationToken);
    }
}

/// <summary>
/// The POS's side of the wire: a fixed answer, a wait that never ends, or a failed connection.
/// </summary>
internal sealed class FakeHandler : HttpMessageHandler
{
    private readonly Func<CancellationToken, Task<HttpResponseMessage>> _respond;

    private FakeHandler(Func<CancellationToken, Task<HttpResponseMessage>> respond)
    {
        _respond = respond;
    }

    public List<HttpRequestMessage> Requests { get; } = [];

    public List<string> Bodies { get; } = [];

    public static FakeHandler Answering(HttpStatusCode status, string body, Action<HttpResponseMessage>? change = null)
    {
        return new FakeHandler(_ => Task.FromResult(Response(status, body, change)));
    }

    public static FakeHandler Waiting()
    {
        return new FakeHandler(WaitForeverAsync);
    }

    public static FakeHandler Throwing(Exception exception)
    {
        return new FakeHandler(_ => Task.FromException<HttpResponseMessage>(exception));
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (request.Content is not null)
        {
            string body = await request.Content.ReadAsStringAsync(cancellationToken);
            Bodies.Add(body);
        }

        return await _respond(cancellationToken);
    }

    private static HttpResponseMessage Response(HttpStatusCode status, string body, Action<HttpResponseMessage>? change)
    {
        HttpResponseMessage response = new(status)
        {
            Content = new StringContent(body),
        };
        change?.Invoke(response);
        return response;
    }

    private static async Task<HttpResponseMessage> WaitForeverAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return new HttpResponseMessage(HttpStatusCode.OK);
    }
}
