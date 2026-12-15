using System.Text;
using System.Text.Json;

namespace OpsPortal.ApiTests;

/// <summary>
/// Builds the <c>X-MS-CLIENT-PRINCIPAL</c> header App Service sends after sign-in.
/// <see href="https://learn.microsoft.com/azure/app-service/configure-authentication-user-identities#decode-the-client-principal-header"/>
/// </summary>
internal static class Identity
{
    public const string HeaderName = "X-MS-CLIENT-PRINCIPAL";

    public const string NameHeaderName = "X-MS-CLIENT-PRINCIPAL-NAME";

    public const string AdminDirectoryId = "11111111-1111-1111-1111-111111111111";

    public const string AdminObjectId = "22222222-2222-2222-2222-222222222222";

    public const string AdminId = "aad|" + AdminDirectoryId + "|" + AdminObjectId;

    public const string OtherDirectoryId = "33333333-3333-3333-3333-333333333333";

    public const string OtherObjectId = "44444444-4444-4444-4444-444444444444";

    public const string OtherId = "aad|" + OtherDirectoryId + "|" + OtherObjectId;

    private const string MappedDirectoryClaim = "http://schemas.microsoft.com/identity/claims/tenantid";

    private const string MappedObjectClaim = "http://schemas.microsoft.com/identity/claims/objectidentifier";

    private const string ShortDirectoryClaim = "tid";

    private const string ShortObjectClaim = "oid";

    private const string NameClaim = "name";

    /// <summary>The header with the claim names App Service's claims mapping gives.</summary>
    public static string Header(string directoryId, string objectId)
    {
        object[] claims =
        [
            new { typ = MappedDirectoryClaim, val = directoryId },
            new { typ = MappedObjectClaim, val = objectId },
        ];
        return Encode(claims);
    }

    /// <summary>The header with the token's own short claim names.</summary>
    public static string ShortHeader(string directoryId, string objectId)
    {
        object[] claims =
        [
            new { typ = ShortDirectoryClaim, val = directoryId },
            new { typ = ShortObjectClaim, val = objectId },
        ];
        return Encode(claims);
    }

    public static string HeaderWithoutObjectId(string directoryId)
    {
        object[] claims =
        [
            new { typ = MappedDirectoryClaim, val = directoryId },
            new { typ = NameClaim, val = "Someone" },
        ];
        return Encode(claims);
    }

    private static string Encode(object[] claims)
    {
        var principal = new { auth_typ = "aad", claims };
        string json = JsonSerializer.Serialize(principal);
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        return Convert.ToBase64String(bytes);
    }
}
