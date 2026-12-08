using Azure.Security.KeyVault.Secrets;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace OrderPlane.UnitTests.KeyVault;

/// <summary>
/// Only the order plane's own prefixes are loaded; the simulator's raw secret never is (ADR-0022 §3, §5).
/// </summary>
public sealed class PrefixedSecretManagerTests
{
    private readonly PrefixedSecretManager _manager = PrefixedSecretManager.ForOrderPlane();

    [Theory]
    [InlineData("OAuthClients--simulator--SecretHash")]
    [InlineData("Tokens--SigningKey")]
    [InlineData("PosKeys--1042")]
    public void The_order_planes_secrets_are_loaded(string name)
    {
        SecretProperties secret = new(name);

        bool loaded = _manager.Load(secret);

        Assert.True(loaded);
    }

    [Theory]
    [InlineData("Simulator--ClientSecret")]
    public void Other_secrets_are_not_loaded(string name)
    {
        SecretProperties secret = new(name);

        bool loaded = _manager.Load(secret);

        Assert.False(loaded);
    }

    [Fact]
    public void A_pos_key_becomes_its_customers_setting()
    {
        KeyVaultSecret secret = new("PosKeys--1042", "value");

        string key = _manager.GetKey(secret);

        Assert.Equal("PosKeys:1042", key);
    }
}
