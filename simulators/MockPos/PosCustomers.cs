using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MockPos;

/// <summary>
/// Finds the POS customer a key belongs to; the keys are configuration under <c>PosKeys</c> (ADR-0022 §3).
/// </summary>
public sealed class PosCustomers(IConfiguration configuration, ILogger<PosCustomers> logger)
{
    private const string KeysSection = "PosKeys";

    /// <summary>
    /// What App Service leaves in a setting when it can't read the secret.
    /// <see href="https://learn.microsoft.com/azure/app-service/app-service-key-vault-references#troubleshoot-key-vault-references"/>
    /// </summary>
    private const string UnresolvedReference = "@Microsoft.KeyVault(";

    /// <summary>
    /// Compares in fixed time, so a wrong key's timing gives nothing away.
    /// <see href="https://learn.microsoft.com/dotnet/api/system.security.cryptography.cryptographicoperations.fixedtimeequals"/>
    /// </summary>
    public int? FindCustomer(string? apiKey)
    {
        if (string.IsNullOrEmpty(apiKey))
        {
            return null;
        }

        byte[] sent = Encoding.UTF8.GetBytes(apiKey);
        foreach (IConfigurationSection customer in configuration.GetSection(KeysSection).GetChildren())
        {
            string? key = UsableKey(customer);
            if (key is null)
            {
                continue;
            }

            byte[] expected = Encoding.UTF8.GetBytes(key);
            if (CryptographicOperations.FixedTimeEquals(sent, expected))
            {
                return int.Parse(customer.Key, CultureInfo.InvariantCulture);
            }
        }

        return null;
    }

    /// <summary>
    /// An unresolved reference is public text, never a key: anyone could rebuild it from the repository.
    /// </summary>
    private string? UsableKey(IConfigurationSection customer)
    {
        string? key = customer.Value;
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        if (key.StartsWith(UnresolvedReference, StringComparison.Ordinal))
        {
            logger.LogWarning("POS key {Setting} is an unresolved Key Vault reference, so it's ignored.", customer.Path);
            return null;
        }

        return key;
    }
}