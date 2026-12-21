using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace OpsPortal.Api.Clients;

public sealed class GeminiClient(HttpClient http, IOptions<GeminiSettings> options) : IGeminiClient
{
    private const string ModelsUrl = "https://generativelanguage.googleapis.com/v1beta/models";
    private const string ApiKeyHeader = "x-goog-api-key";

    public async Task<JsonElement> GenerateAsync(JsonElement body, CancellationToken cancellationToken)
    {
        GeminiSettings settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.ApiKey) || string.IsNullOrWhiteSpace(settings.Model))
        {
            throw new InvalidOperationException("Configure the Gemini API key and model before sending a request.");
        }

        string model = Uri.EscapeDataString(settings.Model);
        string endpoint = $"{ModelsUrl}/{model}:generateContent";
        using HttpRequestMessage request = new(HttpMethod.Post, endpoint);
        request.Headers.Add(ApiKeyHeader, settings.ApiKey);
        request.Content = JsonContent.Create(body);

        using HttpResponseMessage response = await http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
    }
}
