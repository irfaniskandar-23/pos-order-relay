using System.Text.Json.Serialization;

namespace OpsPortal.Api.Middleware;

/// <summary>
/// The decoded <c>X-MS-CLIENT-PRINCIPAL</c> header.
/// <see href="https://learn.microsoft.com/azure/app-service/configure-authentication-user-identities#decode-the-client-principal-header"/>
/// </summary>
public sealed record ClientPrincipalDto(
    [property: JsonPropertyName("claims")]
    IReadOnlyList<ClientPrincipalClaimDto>? Claims
);

public sealed record ClientPrincipalClaimDto(
    [property: JsonPropertyName("typ")]
    string Typ,

    [property: JsonPropertyName("val")]
    string Val
);
