using Azure.Security.KeyVault.Secrets;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace OrderPlane.UnitTests.KeyVault;

/// <summary>
/// Only the order plane's own prefixes are loaded; the simulator's raw secret never is (ADR-0022 §5).
/// </summary>
public sealed class PrefixedSecretManagerTests
{
    private readonly PrefixedSecretManager _manager = new("OAuthClients--", "Tokens--");

    [Theory]
    [InlineData("OAuthClients--simulator--SecretHash")]
    [InlineData("Tokens--SigningKey")]
    public void The_order_planes_secrets_are_loaded(string name)
    {
        SecretProperties secret = new(name);

        bool loaded = _manager.Load(secret);

        Assert.True(loaded);
    }

    [Theory]
    [InlineData("Simulator--ClientSecret")]
    [InlineData("PosKeys--customer-1")]
    public void Other_secrets_are_not_loaded(string name)
    {
        SecretProperties secret = new(name);

        bool loaded = _manager.Load(secret);

        Assert.False(loaded);
    }
}
