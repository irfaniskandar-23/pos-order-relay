using System.Net.Http.Headers;
using System.Net.Http.Json;
using AdminApi;
using Azure.Core;
using Azure.Identity;

namespace OpsPortal.Api.Clients;

/// <summary>Calls the order plane with an Entra token for the admin API, never a secret (ADR-0022 §4).</summary>
public sealed class OrderPlaneClient(HttpClient http, TokenCredential credential, OrderPlaneSettings settings) : IOrderPlaneClient
{
    private const string BearerScheme = "Bearer";

    public async Task<RerunResponseDto> RerunAsync(RerunRequestDto request, CancellationToken cancellationToken)
    {
        string scope = $"api://{settings.AdminApiClientId}/.default";
        TokenRequestContext tokenRequest = new([scope]);

        HttpResponseMessage response;
        try
        {
            AccessToken token = await credential.GetTokenAsync(tokenRequest, cancellationToken);
            using HttpRequestMessage message = new(HttpMethod.Post, AdminRoutes.Rerun);
            message.Headers.Authorization = new AuthenticationHeaderValue(BearerScheme, token.Token);
            message.Content = JsonContent.Create(request);
            response = await http.SendAsync(message, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or AuthenticationFailedException)
        {
            throw new OrderPlaneCallFailedException("The order plane didn't answer.", exception);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new OrderPlaneCallFailedException($"The order plane answered {(int)response.StatusCode}.");
            }

            RerunResponseDto? body = await response.Content.ReadFromJsonAsync<RerunResponseDto>(cancellationToken);
            if (body is null)
            {
                throw new OrderPlaneCallFailedException("The order plane's answer was empty.");
            }

            return body;
        }
    }
}
