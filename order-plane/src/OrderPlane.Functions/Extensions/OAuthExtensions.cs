using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OrderPlane.Functions.Config;
using OrderPlane.Functions.Core.Tokens;
using OrderPlane.Functions.Functions.Access;

namespace Microsoft.Extensions.Hosting;

public static class OAuthExtensions
{
    /// <summary>
    /// Grab's OAuth (ADR-0022 §1): issuing tokens, and checking them on the webhook.
    /// </summary>
    public static IHostApplicationBuilder AddOAuth(this IHostApplicationBuilder builder)
    {
        builder.Services.AddOptions<TokenOptions>()
            .BindConfiguration(TokenOptions.SectionName)
            .ValidateDataAnnotations();

        builder.Services.AddOptions<Dictionary<string, OAuthClient>>()
            .BindConfiguration(OAuthClient.SectionName);

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<TokenService>();

        bool isDevelopment = builder.Environment.IsDevelopment();
        builder.Services.AddSingleton(services => CreateSigningCredentials(services, isDevelopment));
        builder.Services.AddSingleton(CreateGrabTokenCheck);

        return builder;
    }

    /// <summary>
    /// Development signs with a throwaway key. Every other environment needs the configured key, or fails (ADR-0022 §1).
    /// </summary>
    private static SigningCredentials CreateSigningCredentials(IServiceProvider services, bool isDevelopment)
    {
        var rsa = RSA.Create(2048);

        if (!isDevelopment)
        {
            TokenOptions options = services.GetRequiredService<IOptions<TokenOptions>>().Value;
            if (string.IsNullOrEmpty(options.SigningKey))
            {
                throw new InvalidOperationException($"{TokenOptions.SectionName}:{nameof(TokenOptions.SigningKey)} is not set.");
            }

            rsa.ImportFromPem(options.SigningKey);
        }

        RsaSecurityKey key = new(rsa);
        key.KeyId = CreateKeyId(key);
        return new SigningCredentials(key, SecurityAlgorithms.RsaSha256);
    }

    private static GrabTokenCheck CreateGrabTokenCheck(IServiceProvider services)
    {
        TokenOptions options = services.GetRequiredService<IOptions<TokenOptions>>().Value;
        SigningCredentials signingCredentials = services.GetRequiredService<SigningCredentials>();
        RsaSecurityKey publicKey = PublicHalfOf((RsaSecurityKey)signingCredentials.Key);
        return new GrabTokenCheck(options, publicKey);
    }

    private static RsaSecurityKey PublicHalfOf(RsaSecurityKey signingKey)
    {
        RSAParameters publicParameters = signingKey.Rsa.ExportParameters(includePrivateParameters: false);
        RsaSecurityKey publicKey = new(publicParameters);
        publicKey.KeyId = signingKey.KeyId;
        return publicKey;
    }

    /// <summary>
    /// The key's own thumbprint, so a new key always gets a new <c>kid</c>.
    /// <see href="https://www.rfc-editor.org/rfc/rfc7638"/>
    /// </summary>
    private static string CreateKeyId(RsaSecurityKey key)
    {
        byte[] thumbprint = key.ComputeJwkThumbprint();
        return Base64UrlEncoder.Encode(thumbprint);
    }
}
