using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace OrderPlane.UnitTests.KeyVault;

/// <summary>
/// Live, the app reads Key Vault with its user-assigned identity, so it must know that identity's client ID.
/// </summary>
public sealed class KeyVaultSecretsTests
{
    [Fact]
    public void A_vault_without_an_identity_client_id_throws()
    {
        HostApplicationBuilder builder = BuilderWith(new Dictionary<string, string?>
        {
            ["KeyVault:Uri"] = "https://example.vault.azure.net/",
        });

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => builder.AddKeyVaultSecrets());

        Assert.Contains("Identity:ClientId", error.Message);
    }

    [Fact]
    public void No_vault_needs_no_identity()
    {
        HostApplicationBuilder builder = BuilderWith([]);

        builder.AddKeyVaultSecrets();
    }

    private static HostApplicationBuilder BuilderWith(Dictionary<string, string?> settings)
    {
        HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(settings);
        return builder;
    }
}
