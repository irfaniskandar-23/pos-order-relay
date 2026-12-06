using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;

namespace OrderPlane.Functions.Tokens;

// The signing key on a laptop and in the tests (ADR-0022 §1, "Running locally"). Key Vault has no local
// emulator, so the key is made in memory at startup and dies with the process. Program.cs registers it
// only in Development, so a live app can never sign with it.
public sealed class LocalTokenKey : ITokenKey, IDisposable
{
    private readonly RSA _rsa = RSA.Create(2048);
    private readonly IReadOnlyCollection<SecurityKey> _checkingKeys;

    public LocalTokenKey()
    {
        _checkingKeys = [new RsaSecurityKey(_rsa.ExportParameters(includePrivateParameters: false)) { KeyId = KeyId }];
    }

    public string KeyId => "local";

    public Task<byte[]> SignAsync(byte[] data, CancellationToken cancellationToken) =>
        Task.FromResult(_rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

    public Task<IReadOnlyCollection<SecurityKey>> GetCheckingKeysAsync(CancellationToken cancellationToken) =>
        Task.FromResult(_checkingKeys);

    public void Dispose() => _rsa.Dispose();
}
