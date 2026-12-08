using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.Functions.Core.Processing;
using PosApi;

namespace OrderPlane.Functions.Adapters.Pos;

/// <summary>
/// One call to the POS, with the client's timeout and no retry handler: the processor classifies every outcome (ADR-0003 §7).
/// </summary>
public sealed class HttpPos(HttpClient client) : IPos
{
    private const string CreatePath = "orders";

    /// <summary>
    /// A success must name the POS's number; one that doesn't is not taken as created.
    /// </summary>
    private static readonly JsonSerializerOptions _createdOptions = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
    };

    public async Task<PosAnswer> CreateAsync(StandardOrder order, Guid posStoreId, string posKey, string idempotencyKey, CancellationToken cancellationToken)
    {
        PosOrderRequestDto body = PosOrderMapper.ToRequest(order, posStoreId.ToString());
        using HttpRequestMessage request = new(HttpMethod.Post, CreatePath);
        request.Headers.Add(PosHeaders.ApiKey, posKey);
        request.Headers.Add(PosHeaders.IdempotencyKey, idempotencyKey);
        request.Content = JsonContent.Create(body);

        var timer = Stopwatch.StartNew();
        try
        {
            using HttpResponseMessage response = await client.SendAsync(request, cancellationToken);
            return await ReadAsync(response, ElapsedMs(timer), cancellationToken);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return PosAnswer.NoAnswer(true, ElapsedMs(timer));
        }
        catch (HttpRequestException)
        {
            return PosAnswer.NoAnswer(false, ElapsedMs(timer));
        }
    }

    private static async Task<PosAnswer> ReadAsync(HttpResponseMessage response, int durationMs, CancellationToken cancellationToken)
    {
        int statusCode = (int)response.StatusCode;
        string text = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var answered = PosAnswer.Answered(statusCode, null, text, durationMs);
            return WithRetryAfter(answered, response.Headers.RetryAfter);
        }

        int? posOrderId = ReadPosOrderId(text);
        if (posOrderId is null)
        {
            return PosAnswer.Answered(statusCode, null, text, durationMs);
        }

        return PosAnswer.Answered(statusCode, posOrderId, null, durationMs);
    }

    private static int? ReadPosOrderId(string text)
    {
        try
        {
            PosOrderCreatedDto? created = JsonSerializer.Deserialize<PosOrderCreatedDto>(text, _createdOptions);
            if (created is null)
            {
                return null;
            }

            return created.PosOrderId;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// <c>Retry-After</c> is either seconds or an HTTP date.
    /// <see href="https://www.rfc-editor.org/rfc/rfc9110#field.retry-after"/>
    /// </summary>
    private static PosAnswer WithRetryAfter(PosAnswer answer, RetryConditionHeaderValue? retryAfter)
    {
        if (retryAfter is null)
        {
            return answer;
        }

        return answer with { RetryAfter = retryAfter.Delta, RetryAt = retryAfter.Date };
    }

    private static int ElapsedMs(Stopwatch timer)
    {
        return (int)timer.ElapsedMilliseconds;
    }
}
