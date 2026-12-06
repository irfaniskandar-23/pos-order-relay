using System.Security.Cryptography;
using System.Text;

namespace OrderPlane.Functions.Tokens;

// The clients allowed to ask for tokens, by client ID (ADR-0022 §1). Live, each property is a Key Vault
// secret named OAuthClients--{clientId}--{Property}, which configuration reads as OAuthClients:{clientId}:{Property}.
// Locally the AppHost sets the same names.
public sealed class OAuthClients : Dictionary<string, OAuthClient>
{
    // Client IDs are compared exactly, as OAuth treats them.
    public OAuthClients() : base(StringComparer.Ordinal)
    {
    }
}

public sealed class OAuthClient
{
    // The platform code from ADR-0007, such as "grab". It becomes the token's platform claim.
    public string Platform { get; set; } = "";

    // SHA-256 of the current secret, in hex. The secret itself is never stored.
    public string SecretHash { get; set; } = "";

    // SHA-256 of the previous secret, only while a rotation is under way.
    public string? PreviousSecretHash { get; set; }

    // The scopes this client may ask for, separated by spaces.
    public string AllowedScopes { get; set; } = "";

    public bool SecretMatches(string secret)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(secret));
        return Matches(hash, SecretHash) || Matches(hash, PreviousSecretHash);
    }

    public bool Allows(IEnumerable<string> scopes)
    {
        string[] allowed = AllowedScopes.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return scopes.All(scope => allowed.Contains(scope, StringComparer.Ordinal));
    }

    // In constant time, so how long a wrong secret takes to refuse says nothing about how close it was.
    private static bool Matches(byte[] hash, string? storedHex) =>
        !string.IsNullOrEmpty(storedHex)
        && CryptographicOperations.FixedTimeEquals(hash, Convert.FromHexString(storedHex));
}
