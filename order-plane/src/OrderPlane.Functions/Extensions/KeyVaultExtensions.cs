using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Azure.Identity;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.Hosting;

public static class KeyVaultExtensions
{
    private const string VaultUriSetting = "KeyVault:Uri";
    private const string IdentityClientIdSetting = "Identity:ClientId";

    /// <summary>
    /// Loads the order plane's secrets from Key Vault with its user-assigned identity (ADR-0022 §1, §3).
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
            Manager = PrefixedSecretManager.ForOrderPlane(),
            ReloadInterval = TimeSpan.FromMinutes(30),
        };

        builder.Configuration.AddAzureKeyVault(new Uri(vaultUri), credential, options);
        return builder;
    }
}
