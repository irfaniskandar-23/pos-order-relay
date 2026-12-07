using System.Security.Cryptography;
using System.Text;
using Aspire.Hosting.Azure;
using Microsoft.Extensions.Configuration;

namespace Aspire.Hosting;

public static class LocalOAuthExtensions
{
    private const string Audience = "order-plane-webhooks";
    private const string Platform = "grab";
    private const string Scope = "food.partner_api";

    /// <summary>
    /// Gives the order plane the local OAuth client from appsettings.json, as a hash like live (ADR-0022 §1).
    /// </summary>
    public static IResourceBuilder<AzureFunctionsProjectResource> WithLocalOAuth(
        this IResourceBuilder<AzureFunctionsProjectResource> orderPlane,
        IConfiguration configuration)
    {
        string clientId = configuration["LocalOAuthClient:ClientId"]!;
        string secret = configuration["LocalOAuthClient:Secret"]!;
        string secretHash = HashOf(secret);

        orderPlane.WithEnvironment("Tokens__Issuer", orderPlane.GetEndpoint("http"));
        orderPlane.WithEnvironment("Tokens__Audience", Audience);
        orderPlane.WithEnvironment($"OAuthClients__{clientId}__Platform", Platform);
        orderPlane.WithEnvironment($"OAuthClients__{clientId}__SecretHash", secretHash);
        orderPlane.WithEnvironment($"OAuthClients__{clientId}__AllowedScopes", Scope);

        return orderPlane;
    }

    private static string HashOf(string secret)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(secret);
        byte[] hash = SHA256.HashData(bytes);
        return Convert.ToHexStringLower(hash);
    }
}
