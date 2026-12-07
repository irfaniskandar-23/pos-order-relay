using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Azure.Identity;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.Hosting;

public static class KeyVaultExtensions
{
    private const string VaultUriSetting = "KeyVault:Uri";
    private const string OAuthClientsPrefix = "OAuthClients--";
    private const string TokensPrefix = "Tokens--";

    /// <summary>
    /// Loads the OAuth clients and the signing key from Key Vault, when a vault is configured (ADR-0022 §1).
    /// </summary>
    public static IHostApplicationBuilder AddKeyVaultSecrets(this IHostApplicationBuilder builder)
    {
        string? vaultUri = builder.Configuration[VaultUriSetting];
        if (string.IsNullOrEmpty(vaultUri))
        {
            return builder;
        }

        ManagedIdentityCredential credential = new(ManagedIdentityId.SystemAssigned);

        AzureKeyVaultConfigurationOptions options = new()
        {
            Manager = new PrefixedSecretManager(OAuthClientsPrefix, TokensPrefix),
            ReloadInterval = TimeSpan.FromMinutes(30),
        };

        builder.Configuration.AddAzureKeyVault(new Uri(vaultUri), credential, options);
        return builder;
    }
}
