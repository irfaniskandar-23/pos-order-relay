using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace OrderPlane.Functions.Extensions;

public static class HttpRequestExtensions
{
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
