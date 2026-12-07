using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using OrderPlane.Functions.Core.Tokens;
using OrderPlane.Functions.Models.Tokens;

namespace OrderPlane.Functions.Functions.Tokens;

/// <summary>
/// The token endpoint Grab calls before it sends orders (ADR-0022 §1).
/// </summary>
public sealed class TokenFunction(TokenService tokenService)
{
    private const string BearerTokenType = "Bearer";

    [Function("token")]
    public async Task<IActionResult> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "oauth/token")] HttpRequest request,
        CancellationToken cancellationToken)
    {
        MarkNotCacheable(request);

        TokenRequestDto? body = await ReadBodyAsync(request, cancellationToken);
        if (body is null)
        {
            return Refuse(OAuthErrors.InvalidRequest);
        }

        bool bodyIsValid = Validator.TryValidateObject(body, new ValidationContext(body), null, validateAllProperties: true);
        if (!bodyIsValid)
        {
            return Refuse(OAuthErrors.InvalidRequest);
        }

        TokenRequest tokenRequest = new(body.GrantType!, body.ClientId!, body.ClientSecret!, body.Scope);
        TokenResult result = tokenService.Issue(tokenRequest);
        if (result.Error is not null)
        {
            return Refuse(result.Error);
        }

        TokenResponseDto response = new(result.AccessToken!, BearerTokenType, result.ExpiresIn);
        return new OkObjectResult(response);
    }

    /// <summary>
    /// A token, or a refusal, must never be cached.
    /// <see href="https://www.rfc-editor.org/rfc/rfc6749#section-5.1"/>
    /// </summary>
    private static void MarkNotCacheable(HttpRequest request)
    {
        request.HttpContext.Response.Headers.CacheControl = "no-store";
    }

    private static async Task<TokenRequestDto?> ReadBodyAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<TokenRequestDto>(request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ObjectResult Refuse(string error)
    {
        ObjectResult refusal = new(new TokenErrorDto(error));
        refusal.StatusCode = StatusCodeFor(error);
        return refusal;
    }

    /// <summary>
    /// <c>invalid_client</c> is 401, because the caller failed to prove who it is. Every other refusal is 400.
    /// <see href="https://www.rfc-editor.org/rfc/rfc6749#section-5.2"/>
    /// </summary>
    private static int StatusCodeFor(string error)
    {
        if (error == OAuthErrors.InvalidClient)
        {
            return StatusCodes.Status401Unauthorized;
        }

        return StatusCodes.Status400BadRequest;
    }
}
