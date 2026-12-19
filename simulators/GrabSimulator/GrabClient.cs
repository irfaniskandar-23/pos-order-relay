using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;

namespace GrabSimulator;

/// <summary>
/// Plays Grab: gets a token as Grab's client, then posts order webhooks (ADR-0022 §1).
/// </summary>
public sealed class GrabClient(HttpClient http, SimulatorSettings settings)
{
    private const string TokenPath = "oauth/token";

    private const string WebhookPath = "webhooks/grab/orders";

    private const string GrantType = "client_credentials";

    private const string Scope = "food.partner_api";

    private const string JsonType = "application/json";

    private const string Bearer = "Bearer";

    private string _token = "";

    /// <summary>
    /// Sends one webhook and returns how long the order plane took to save it.
    /// </summary>
    public async Task<TimeSpan> SendAsync(PlannedOrder order, CancellationToken cancellationToken)
    {
        string token = await TokenAsync(cancellationToken);
        using HttpRequestMessage request = new(HttpMethod.Post, WebhookPath);
        request.Headers.Authorization = new AuthenticationHeaderValue(Bearer, token);
        request.Content = new StringContent(order.Body, Encoding.UTF8, JsonType);

        var timer = Stopwatch.StartNew();
        using HttpResponseMessage response = await http.SendAsync(request, cancellationToken);
        timer.Stop();

        if (response.StatusCode != HttpStatusCode.OK)
        {
            string reply = await response.Content.ReadAsStringAsync(cancellationToken);
            int status = (int)response.StatusCode;
            throw new SimulatorException($"The order plane answered {status} to order {order.Details.OrderId}: {reply}");
        }

        return timer.Elapsed;
    }

    /// <summary>
    /// One token per run: each command is a short run, well inside the token's lifetime.
    /// </summary>
    private async Task<string> TokenAsync(CancellationToken cancellationToken)
    {
        if (_token.Length > 0)
        {
            return _token;
        }

        TokenRequestDto body = new(settings.ClientId, settings.ClientSecret, GrantType, Scope);
        using HttpResponseMessage response = await http.PostAsJsonAsync(TokenPath, body, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            int status = (int)response.StatusCode;
            throw new SimulatorException($"The order plane refused Grab's client a token ({status}). Check the client ID and secret.");
        }

        TokenResponseDto? answer = await response.Content.ReadFromJsonAsync<TokenResponseDto>(cancellationToken);
        _token = answer!.AccessToken;
        return _token;
    }
}
