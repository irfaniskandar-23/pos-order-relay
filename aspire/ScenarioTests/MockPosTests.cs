using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Aspire.Hosting.Testing;
using PosApi;
using Xunit;

/// <summary>
/// The mock POS answers like a POS without key support: a true 409, forced failures, a key check (M1.9 design).
/// </summary>
public class MockPosTests(RunningSystem system)
{
    private const string Orders = "/orders";

    private const string TeaCode = "teh-tarik";

    private const string ForcedError = "mock-pos-error";

    private const string ForcedTimeout = "mock-pos-timeout";

    [Fact]
    public async Task A_new_order_is_created_and_a_repeat_gets_409_with_the_same_number()
    {
        PosOrderRequestDto order = NewOrder(TeaCode);

        using HttpResponseMessage first = await PostAsync(order, system.PosKey);
        using HttpResponseMessage repeat = await PostAsync(order, system.PosKey);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, repeat.StatusCode);
        int created = await NumberOfAsync(first);
        Assert.True(created >= 100_000);
        Assert.Equal(created, await NumberOfAsync(repeat));
    }

    [Fact]
    public async Task Two_creates_at_once_make_one_order()
    {
        PosOrderRequestDto order = NewOrder(TeaCode);

        Task<HttpResponseMessage> one = PostAsync(order, system.PosKey);
        Task<HttpResponseMessage> two = PostAsync(order, system.PosKey);
        HttpResponseMessage[] replies = await Task.WhenAll(one, two);

        HttpStatusCode[] codes = replies.Select(reply => reply.StatusCode).Order().ToArray();
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], codes);
        Assert.Equal(await NumberOfAsync(replies[0]), await NumberOfAsync(replies[1]));
    }

    [Fact]
    public async Task A_created_order_is_found_by_its_external_id()
    {
        PosOrderRequestDto order = NewOrder(TeaCode);
        using HttpResponseMessage created = await PostAsync(order, system.PosKey);

        using HttpResponseMessage found = await GetAsync(order.ExternalOrderId, system.PosKey);

        Assert.Equal(HttpStatusCode.OK, found.StatusCode);
        PosOrderDto? stored = await found.Content.ReadFromJsonAsync<PosOrderDto>(Ct);
        Assert.Equal(await NumberOfAsync(created), stored!.PosOrderId);
        Assert.Equal(order.Lines, stored.Lines);
    }

    [Fact]
    public async Task An_unknown_order_is_not_found()
    {
        using HttpResponseMessage found = await GetAsync(NewId(), system.PosKey);

        Assert.Equal(HttpStatusCode.NotFound, found.StatusCode);
    }

    [Fact]
    public async Task An_update_is_accepted_even_for_an_order_it_forgot()
    {
        PosOrderRequestDto order = NewOrder(TeaCode);
        int forgotten = Random.Shared.Next(100_000, int.MaxValue);

        using HttpResponseMessage updated = await PutAsync(forgotten, order, system.PosKey);
        using HttpResponseMessage found = await GetAsync(order.ExternalOrderId, system.PosKey);

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        PosOrderDto? stored = await found.Content.ReadFromJsonAsync<PosOrderDto>(Ct);
        Assert.Equal(forgotten, stored!.PosOrderId);
    }

    [Fact]
    public async Task A_forced_error_saves_nothing()
    {
        PosOrderRequestDto order = NewOrder(ForcedError);

        using HttpResponseMessage response = await PostAsync(order, system.PosKey);
        using HttpResponseMessage found = await GetAsync(order.ExternalOrderId, system.PosKey);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        PosErrorDto? error = await response.Content.ReadFromJsonAsync<PosErrorDto>(Ct);
        Assert.False(string.IsNullOrWhiteSpace(error!.Error));
        Assert.Equal(HttpStatusCode.NotFound, found.StatusCode);
    }

    [Fact]
    public async Task A_forced_timeout_answers_late_and_saves_the_order()
    {
        PosOrderRequestDto order = NewOrder(ForcedTimeout);
        var clock = Stopwatch.StartNew();

        using HttpResponseMessage late = await PostAsync(order, system.PosKey);
        TimeSpan waited = clock.Elapsed;
        using HttpResponseMessage repeat = await PostAsync(order, system.PosKey);

        Assert.True(waited >= TimeSpan.FromSeconds(2));
        Assert.Equal(HttpStatusCode.Created, late.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, repeat.StatusCode);
        Assert.Equal(await NumberOfAsync(late), await NumberOfAsync(repeat));
    }

    /// <summary>
    /// A create that fails must never have claimed the order: a 409 always means the POS has it.
    /// </summary>
    [Fact]
    public async Task Failed_creates_at_once_never_get_409()
    {
        PosOrderRequestDto order = NewOrder(ForcedError);

        IEnumerable<Task<HttpResponseMessage>> calls = Enumerable.Range(0, 8).Select(_ => PostAsync(order, system.PosKey));
        HttpResponseMessage[] replies = await Task.WhenAll(calls);
        using HttpResponseMessage found = await GetAsync(order.ExternalOrderId, system.PosKey);

        Assert.All(replies, reply => Assert.Equal(HttpStatusCode.InternalServerError, reply.StatusCode));
        Assert.Equal(HttpStatusCode.NotFound, found.StatusCode);
    }

    [Fact]
    public async Task An_order_with_an_empty_line_is_refused()
    {
        PosOrderRequestDto order = NewOrder(TeaCode) with { Lines = [null!] };

        using HttpResponseMessage response = await PostAsync(order, system.PosKey);
        using HttpResponseMessage found = await GetAsync(order.ExternalOrderId, system.PosKey);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, found.StatusCode);
    }
    [Fact]
    public async Task An_order_without_an_id_is_refused()
    {
        PosOrderRequestDto order = NewOrder(TeaCode) with { ExternalOrderId = "" };

        using HttpResponseMessage response = await PostAsync(order, system.PosKey);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task An_order_without_lines_is_refused()
    {
        PosOrderRequestDto order = NewOrder(TeaCode) with { Lines = [] };

        using HttpResponseMessage response = await PostAsync(order, system.PosKey);
        using HttpResponseMessage found = await GetAsync(order.ExternalOrderId, system.PosKey);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, found.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong")]
    [InlineData("case")]
    public async Task A_missing_or_wrong_key_is_refused(string? key)
    {
        string? sent = key;
        if (key == "case")
        {
            sent = WithFirstLetterFlipped(system.PosKey);
        }

        using HttpResponseMessage response = await PostAsync(NewOrder(TeaCode), sent);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string NewId()
    {
        return Guid.NewGuid().ToString("N");
    }

    private static PosOrderRequestDto NewOrder(string itemCode)
    {
        PosOrderLineDto line = new(itemCode, 1, 450);
        return new PosOrderRequestDto(NewId(), "store-1", [line]);
    }

    /// <summary>
    /// The key with its first letter's case swapped, so it differs only by case.
    /// </summary>
    private static string WithFirstLetterFlipped(string key)
    {
        int index = key.ToList().FindIndex(char.IsLetter);
        char letter = key[index];
        char flipped = char.ToLowerInvariant(letter);
        if (char.IsLower(letter))
        {
            flipped = char.ToUpperInvariant(letter);
        }

        return key[..index] + flipped + key[(index + 1)..];
    }

    private static async Task<int> NumberOfAsync(HttpResponseMessage response)
    {
        PosOrderCreatedDto? created = await response.Content.ReadFromJsonAsync<PosOrderCreatedDto>(Ct);
        return created!.PosOrderId;
    }

    private async Task<HttpResponseMessage> PostAsync(PosOrderRequestDto order, string? key)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, Orders);
        request.Content = JsonContent.Create(order);
        return await SendAsync(request, key);
    }

    private async Task<HttpResponseMessage> PutAsync(int posOrderId, PosOrderRequestDto order, string? key)
    {
        using HttpRequestMessage request = new(HttpMethod.Put, $"{Orders}/{posOrderId}");
        request.Content = JsonContent.Create(order);
        return await SendAsync(request, key);
    }

    private async Task<HttpResponseMessage> GetAsync(string externalOrderId, string? key)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, $"{Orders}/{externalOrderId}");
        return await SendAsync(request, key);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, string? key)
    {
        if (key is not null)
        {
            request.Headers.Add(PosHeaders.ApiKey, key);
        }

        using HttpClient http = system.App.CreateHttpClient("mock-pos");
        return await http.SendAsync(request, Ct);
    }
}
