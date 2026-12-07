using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace OrderPlane.Functions.Extensions;

public static class HttpRequestExtensions
{
    /// <summary>
    /// Throws on a byte that isn't UTF-8, instead of silently swapping it for a replacement character.
    /// </summary>
    private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// The body exactly as sent, never re-serialized (ADR-0003 §3). Bytes that aren't UTF-8 can't be JSON, so they throw <see cref="InvalidJsonBodyException"/>.
    /// </summary>
    public static async Task<string> ReadRawBodyAsync(this HttpRequest request, CancellationToken cancellationToken)
    {
        using StreamReader reader = new(request.Body, _strictUtf8, detectEncodingFromByteOrderMarks: false);
        try
        {
            return await reader.ReadToEndAsync(cancellationToken);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidJsonBodyException(exception);
        }
    }

    /// <summary>
    /// Reads the caller's JSON body. Malformed JSON, or the literal <c>null</c>, throws <see cref="InvalidJsonBodyException"/> (ADR-0026).
    /// </summary>
    public static async Task<T> ReadJsonBodyAsync<T>(this HttpRequest request, CancellationToken cancellationToken)
    {
        T? body;
        try
        {
            body = await JsonSerializer.DeserializeAsync<T>(request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException exception)
        {
            throw new InvalidJsonBodyException(exception);
        }

        if (body is null)
        {
            throw new InvalidJsonBodyException(null);
        }

        return body;
    }
}
