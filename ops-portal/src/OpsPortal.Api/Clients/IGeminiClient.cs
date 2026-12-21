using System.Text.Json;

namespace OpsPortal.Api.Clients;

public interface IGeminiClient
{
    Task<JsonElement> GenerateAsync(JsonElement body, CancellationToken cancellationToken);
}
