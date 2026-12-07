using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OrderPlane.Functions.Core.Tokens;
using OrderPlane.Functions.Functions.Access;
using Xunit;

namespace OrderPlane.UnitTests.Access;

/// <summary>
/// The token service and the token check, both from <c>AddOAuth</c>, agree on the key and the facts.
/// </summary>
public sealed class OAuthWiringTests
{
    private const string ClientId = "simulator";
    private const string Secret = "the-right-secret";

    [Fact]
    public async Task A_token_the_service_issues_passes_the_check()
    {
        using IHost host = BuildDevelopmentHost();
        using IServiceScope scope = host.Services.CreateScope();

        TokenService tokenService = scope.ServiceProvider.GetRequiredService<TokenService>();
        TokenRequest request = new("client_credentials", ClientId, Secret, null);
        TokenResult result = tokenService.Issue(request);

        GrabTokenCheck check = host.Services.GetRequiredService<GrabTokenCheck>();
        AccessDecision decision = await check.CheckAsync($"Bearer {result.AccessToken}");

        Assert.Equal(AccessDecision.Allowed, decision);
    }

    private static IHost BuildDevelopmentHost()
    {
        HostApplicationBuilderSettings settings = new()
        {
            EnvironmentName = Environments.Development,
        };

        HostApplicationBuilder builder = Host.CreateApplicationBuilder(settings);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Tokens:Issuer"] = "http://localhost:7071",
            ["Tokens:Audience"] = "order-plane-webhooks",
            [$"OAuthClients:{ClientId}:Platform"] = "grab",
            [$"OAuthClients:{ClientId}:SecretHash"] = HashOf(Secret),
            [$"OAuthClients:{ClientId}:AllowedScopes"] = "food.partner_api",
        });

        builder.AddOAuth();
        return builder.Build();
    }

    private static string HashOf(string secret)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(secret);
        byte[] hash = SHA256.HashData(bytes);
        return Convert.ToHexStringLower(hash);
    }
}
