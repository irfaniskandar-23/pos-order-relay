using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace OpsPortal.Api.Middleware;

/// <summary>
/// Turns App Service's sign-in, or the laptop's pretend person, into the signed-in person and their role (ADR-0023 §1).
/// </summary>
public sealed class EasyAuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IHostEnvironment environment,
    IConfiguration configuration,
    IOptionsMonitor<AccessSettings> access)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "EasyAuth";

    private const string PrincipalHeader = "X-MS-CLIENT-PRINCIPAL";

    /// <summary>
    /// A readable name, such as an e-mail address; never used for roles (ADR-0023 §2).
    /// <see href="https://learn.microsoft.com/azure/app-service/configure-authentication-user-identities#access-user-claims-in-app-code"/>
    /// </summary>
    private const string NameHeader = "X-MS-CLIENT-PRINCIPAL-NAME";

    private const string EasyAuthSwitch = "WEBSITE_AUTH_ENABLED";

    private const string PretendPerson = "DevSignIn:UserId";

    private const string ProviderPrefix = "aad|";

    /// <summary>The short claim name, and the one App Service's claims mapping gives (V7).</summary>
    private static readonly string[] _directoryClaims = ["tid", "http://schemas.microsoft.com/identity/claims/tenantid"];

    private static readonly string[] _objectClaims = ["oid", "http://schemas.microsoft.com/identity/claims/objectidentifier"];

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        AuthenticateResult result = Authenticate();
        return Task.FromResult(result);
    }

    /// <summary>The only place the code checks the environment (ADR-0023 §1).</summary>
    private AuthenticateResult Authenticate()
    {
        if (environment.IsDevelopment())
        {
            string? pretendPerson = configuration[PretendPerson];
            return SignIn(pretendPerson, null);
        }

        if (!IsEasyAuthOn())
        {
            return AuthenticateResult.NoResult();
        }

        string? header = Request.Headers[PrincipalHeader];
        if (string.IsNullOrEmpty(header))
        {
            return AuthenticateResult.NoResult();
        }

        string? userId = ReadUserId(header);
        if (userId is null)
        {
            return AuthenticateResult.Fail("The identity header couldn't be read.");
        }

        string? name = Request.Headers[NameHeader];
        return SignIn(userId, name);
    }

    /// <summary>
    /// While sign-in is off, nothing strips the header, so anyone could send one.
    /// <see href="https://learn.microsoft.com/azure/app-service/reference-app-settings#authentication-and-authorization"/>
    /// </summary>
    private bool IsEasyAuthOn()
    {
        string? value = configuration[EasyAuthSwitch];
        return string.Equals(value, "True", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ReadUserId(string header)
    {
        ClientPrincipalDto? principal = Decode(header);
        if (principal is null)
        {
            return null;
        }

        string? directoryId = FindClaim(principal, _directoryClaims);
        string? objectId = FindClaim(principal, _objectClaims);
        if (string.IsNullOrEmpty(directoryId))
        {
            return null;
        }

        if (string.IsNullOrEmpty(objectId))
        {
            return null;
        }

        return ProviderPrefix + directoryId + "|" + objectId;
    }

    private static ClientPrincipalDto? Decode(string header)
    {
        try
        {
            byte[] bytes = Convert.FromBase64String(header);
            string json = Encoding.UTF8.GetString(bytes);
            return JsonSerializer.Deserialize<ClientPrincipalDto>(json);
        }
        catch (FormatException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? FindClaim(ClientPrincipalDto principal, string[] names)
    {
        if (principal.Claims is null)
        {
            return null;
        }

        ClientPrincipalClaimDto? claim = principal.Claims
            .FirstOrDefault(c => names.Contains(c.Typ));
        if (claim is null)
        {
            return null;
        }

        return claim.Val;
    }

    private AuthenticateResult SignIn(string? userId, string? name)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return AuthenticateResult.NoResult();
        }

        var identity = new ClaimsIdentity(SchemeName);
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, userId));

        if (!string.IsNullOrEmpty(name))
        {
            identity.AddClaim(new Claim(ClaimTypes.Name, name));
        }

        string? role = RoleFor(userId);
        if (role is not null)
        {
            identity.AddClaim(new Claim(ClaimTypes.Role, role));
        }

        var person = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(person, SchemeName);
        return AuthenticateResult.Success(ticket);
    }

    /// <summary>No role means signed in but shut out: <c>403</c> (ADR-0023 §2).</summary>
    private string? RoleFor(string userId)
    {
        AccessSettings settings = access.CurrentValue;
        if (settings.AdminUserIds.Contains(userId))
        {
            return PortalRoles.Admin;
        }

        if (settings.AllowPublicReviewers)
        {
            return PortalRoles.Reviewer;
        }

        return null;
    }
}
