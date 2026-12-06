using Microsoft.IdentityModel.Tokens;

namespace OrderPlane.Functions.Tokens;

// The RSA key that signs Grab's tokens, and the public keys that check them (ADR-0022 §1).
// Live, it's a non-exportable key inside Key Vault. In Development, it's LocalTokenKey.
public interface ITokenKey
{
    // Names the key version, in the token's kid header.
    string KeyId { get; }

    // RS256: the SHA-256 of the data, signed with RSA and PKCS#1 v1.5 padding.
    Task<byte[]> SignAsync(byte[] data, CancellationToken cancellationToken);

    // The public keys a valid token may be signed with: during a rotation, the old one and the new one.
    Task<IReadOnlyCollection<SecurityKey>> GetCheckingKeysAsync(CancellationToken cancellationToken);
}
