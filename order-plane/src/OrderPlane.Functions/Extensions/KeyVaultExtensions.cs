using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Azure.Identity;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.Hosting;

public static class KeyVaultExtensions
{
    private const string VaultUriSetting = "KeyVault:Uri";
    private const string IdentityClientIdSetting = "Identity:ClientId";
    private const string OAuthClientsPrefix = "OAuthClients--";
    private const string TokensPrefix = "Tokens--";

    /// <summary>
    /// Loads the OAuth clients and the signing key from Key Vault, when a vault is configured (ADR-0022 §1),
    /// signing in with the app's user-assigned identity.
    /// </summary>
    public static IHostApplicationBuilder AddKeyVaultSecrets(this IHostApplicationBuilder builder)
    {
        string? vaultUri = builder.Configuration[VaultUriSetting];
        if (string.IsNullOrEmpty(vaultUri))
        {
            return builder;
        }

        string? clientId = builder.Configuration[IdentityClientIdSetting];
        if (string.IsNullOrEmpty(clientId))
        {
            throw new InvalidOperationException($"A Key Vault is configured, so {IdentityClientIdSetting} must name the app's identity.");
        }

        var identity = ManagedIdentityId.FromUserAssignedClientId(clientId);
        ManagedIdentityCredential credential = new(identity);

        AzureKeyVaultConfigurationOptions options = new()
        {
            Manager = new PrefixedSecretManager(OAuthClientsPrefix, TokensPrefix),
            ReloadInterval = TimeSpan.FromMinutes(30),
        };

        builder.Configuration.AddAzureKeyVault(new Uri(vaultUri), credential, options);
        return builder;
    }
}
