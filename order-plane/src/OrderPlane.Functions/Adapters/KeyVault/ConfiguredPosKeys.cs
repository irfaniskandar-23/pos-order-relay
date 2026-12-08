using Microsoft.Extensions.Configuration;
using OrderPlane.Functions.Core.Ports;

namespace OrderPlane.Functions.Adapters.KeyVault;

/// <summary>
/// Each POS customer's key from configuration: the AppHost's locally, Key Vault's in Azure (ADR-0022 §3).
/// </summary>
public sealed class ConfiguredPosKeys(IConfiguration configuration) : IPosKeys
{
    private const string Section = "PosKeys";

    public string? Find(int posCustomerId)
    {
        string? key = configuration[$"{Section}:{posCustomerId}"];
        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        return key;
    }
}
