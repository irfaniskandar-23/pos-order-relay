using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace OrderPlane.Functions.Tokens;

// POST /oauth/token: Grab trades its client ID and secret for a 1-hour token (ADR-0022 §1).
public sealed class TokenFunction(TokenService tokens)
{
    // Anonymous: the client ID and secret in the body are the credentials.
    [Function("token")]
    public async Task<IActionResult> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "oauth/token")] HttpRequest request,
        CancellationToken cancellationToken)
    {
        // OAuth forbids caching any token answer, refusals included (RFC 6749 §5.1).
        request.HttpContext.Response.Headers.CacheControl = "no-store";

        TokenRequest? body = await ReadBodyAsync(request, cancellationToken);
        if (body is null)
        {
            return new BadRequestObjectResult(new ErrorAnswer("invalid_request"));
        }

        return await tokens.IssueAsync(body, cancellationToken) switch
        {
            TokenResult.Issued issued => new OkObjectResult(new TokenAnswer(issued.AccessToken, "Bearer", issued.ExpiresIn)),
            TokenResult.Refused refused => new ObjectResult(new ErrorAnswer(refused.Error)) { StatusCode = refused.StatusCode },
            _ => throw new UnreachableException(),
        };
    }

    // Null when the body isn't JSON: OAuth's invalid_request (RFC 6749 §5.2).
    private static async Task<TokenRequest?> ReadBodyAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.HasJsonContentType())
        {
            return null;
        }

        try
        {
            return await request.ReadFromJsonAsync<TokenRequest>(cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record TokenAnswer(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("token_type")] string TokenType,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);

    private sealed record ErrorAnswer([property: JsonPropertyName("error")] string Error);
}
