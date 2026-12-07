using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using OrderPlane.Functions.Core.Tokens;
using OrderPlane.Functions.Extensions;
using OrderPlane.Functions.Models.Tokens;

namespace OrderPlane.Functions.Functions.Tokens;

/// <summary>
/// The token endpoint Grab calls before it sends orders (ADR-0022 §1).
/// <c>invalid_client</c> is 401; every other refusal is 400.
/// <see href="https://www.rfc-editor.org/rfc/rfc6749#section-5.2"/>
/// </summary>
public sealed class TokenFunction(TokenService tokenService)
{
    /// <summary>
    /// The exception handler uses it to answer this function's bad bodies in OAuth's shape.
    /// </summary>
    public const string Name = "token";

    private const string BearerTokenType = "Bearer";

    /// <summary>
    /// A token, or a refusal, must never be cached.
    /// <see href="https://www.rfc-editor.org/rfc/rfc6749#section-5.1"/>
    /// </summary>
    private const string NoStore = "no-store";

    [Function(Name)]
    public async Task<IActionResult> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "oauth/token")] HttpRequest request,
        CancellationToken cancellationToken)
    {
        request.HttpContext.Response.Headers.CacheControl = NoStore;

        TokenRequestDto body = await request.ReadJsonBodyAsync<TokenRequestDto>(cancellationToken);

        bool bodyIsValid = Validator.TryValidateObject(body, new ValidationContext(body), null, validateAllProperties: true);
        if (!bodyIsValid)
        {
            return new BadRequestObjectResult(new TokenErrorDto(OAuthErrors.InvalidRequest));
        }

        TokenRequest tokenRequest = new(body.GrantType!, body.ClientId!, body.ClientSecret!, body.Scope);
        TokenResult result = tokenService.Issue(tokenRequest);

        if (result.Error == OAuthErrors.InvalidClient)
        {
            return new UnauthorizedObjectResult(new TokenErrorDto(result.Error));
        }

        if (result.Error is not null)
        {
            return new BadRequestObjectResult(new TokenErrorDto(result.Error));
        }

        TokenResponseDto response = new(result.AccessToken!, BearerTokenType, result.ExpiresIn);
        return new OkObjectResult(response);
    }
}
