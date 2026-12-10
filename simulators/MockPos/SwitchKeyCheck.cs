using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using PosApi;

namespace MockPos;

/// <summary>
/// Guards the switches with their own key; with no usable key set, the switches don't exist (M2 design).
/// </summary>
public static class SwitchKeyCheck
{
    public const string Header = "X-Switch-Key";

    private const string SwitchesPath = "/switches";

    /// <summary>
    /// What App Service leaves in a setting when it can't read the secret.
    /// <see href="https://learn.microsoft.com/azure/app-service/app-service-key-vault-references#troubleshoot-key-vault-references"/>
    /// </summary>
    private const string UnresolvedReference = "@Microsoft.KeyVault(";

    public static async Task RunAsync(HttpContext context, RequestDelegate next)
    {
        if (!context.Request.Path.StartsWithSegments(SwitchesPath))
        {
            await next(context);
            return;
        }

        IOptions<MockPosOptions> options = context.RequestServices.GetRequiredService<IOptions<MockPosOptions>>();
        string? switchKey = options.Value.SwitchKey;
        if (string.IsNullOrEmpty(switchKey) || switchKey.StartsWith(UnresolvedReference, StringComparison.Ordinal))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        string? sent = context.Request.Headers[Header];
        if (!Matches(sent, switchKey))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new PosErrorDto("The switch key is missing or wrong."));
            return;
        }

        await next(context);
    }

    /// <summary>
    /// Compares in fixed time, so a wrong key's timing gives nothing away.
    /// <see href="https://learn.microsoft.com/dotnet/api/system.security.cryptography.cryptographicoperations.fixedtimeequals"/>
    /// </summary>
    private static bool Matches(string? sent, string expected)
    {
        if (string.IsNullOrEmpty(sent))
        {
            return false;
        }

        byte[] sentBytes = Encoding.UTF8.GetBytes(sent);
        byte[] expectedBytes = Encoding.UTF8.GetBytes(expected);
        return CryptographicOperations.FixedTimeEquals(sentBytes, expectedBytes);
    }
}
