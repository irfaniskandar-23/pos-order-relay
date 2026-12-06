using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using OrderPlane.Functions.Tokens;

namespace OrderPlane.UnitTests.Tokens;

// One Grab client and the services under test, built the way Program.cs builds them.
internal sealed class TokenTestSetup
{
    public const string ClientId = "grab-staging";
    public const string Secret = "0123456789abcdefghijklmnopqrstuv";
    public const string OldSecret = "vutsrqponmlkjihgfedcba9876543210";

    public static readonly TokenSettings Settings = new()
    {
        Issuer = "https://order-plane.example",
        Audience = "order-plane-webhooks",
        Lifetime = TimeSpan.FromHours(1),
    };

    public LocalTokenKey Key { get; } = new();

    public OAuthClients Clients { get; } = new()
    {
        [ClientId] = new OAuthClient
        {
            Platform = "grab",
            SecretHash = Hash(Secret),
            AllowedScopes = TokenService.GrabScope,
        },
    };

    public TokenService Service(TimeProvider? time = null, TokenSettings? settings = null) =>
        new(new FixedOptions<OAuthClients>(Clients), Options.Create(settings ?? Settings), Key, time ?? TimeProvider.System);

    public TokenChecker Checker() => new(Options.Create(Settings), Key);

    public static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    public static TokenRequest Request(string? secret = Secret, string? grantType = "client_credentials", string? scope = null, string? clientId = ClientId) =>
        new(clientId, secret, grantType, scope);
}

// The OAuth clients as configuration would give them, without the reloading.
internal sealed class FixedOptions<T>(T value) : IOptionsMonitor<T>
{
    public T CurrentValue => value;

    public T Get(string? name) => value;

    public IDisposable? OnChange(Action<T, string?> listener) => null;
}

// A clock stopped at a chosen time, to make tokens that have already expired.
internal sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
