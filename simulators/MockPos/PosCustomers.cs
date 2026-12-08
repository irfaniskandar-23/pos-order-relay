using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MockPos;

/// <summary>
/// Finds the POS customer a key belongs to; the keys are configuration under <c>PosKeys</c> (ADR-0022 §3).
/// </summary>
public sealed class PosCustomers(IConfiguration configuration)
{
    private const string KeysSection = "PosKeys";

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
            byte[] expected = Encoding.UTF8.GetBytes(customer.Value ?? "");
            if (CryptographicOperations.FixedTimeEquals(sent, expected))
            {
                return int.Parse(customer.Key, CultureInfo.InvariantCulture);
            }
        }

        return null;
    }
}