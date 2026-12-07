using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Azure.Security.KeyVault.Secrets;

namespace Microsoft.Extensions.Hosting;

/// <summary>
/// Loads only the secrets the order plane needs, so the simulator's raw secret never enters its configuration (ADR-0022 §5).
/// <see href="https://learn.microsoft.com/aspnet/core/security/key-vault-configuration#use-a-key-name-prefix"/>
/// </summary>
public sealed class PrefixedSecretManager(params string[] prefixes) : KeyVaultSecretManager
{
    public override bool Load(SecretProperties secret)
    {
        foreach (string prefix in prefixes)
        {
            if (secret.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
