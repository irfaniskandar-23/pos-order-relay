using Aspire.Hosting.Azure;
using Aspire.Hosting.Dotnet;
using Microsoft.Extensions.Configuration;

namespace Aspire.Hosting;

public static class LocalAdminExtensions
{
    /// <summary>
    /// Stands in for the admin API's client ID; the order plane checks it as the token's audience.
    /// </summary>
    public const string Audience = "local-admin-api";

    /// <summary>
    /// The order plane's admin door trusts the AppHost's shared key, in Development only (M4 design).
    /// </summary>
    public static IResourceBuilder<AzureFunctionsProjectResource> WithLocalAdminDoor(
        this IResourceBuilder<AzureFunctionsProjectResource> orderPlane,
        IConfiguration configuration)
    {
        orderPlane.WithEnvironment("AdminApi__Audience", Audience);
        orderPlane.WithEnvironment("AdminApi__LocalSigningKey", configuration["LocalAdminKey:Key"]!);
        return orderPlane;
    }

    /// <summary>
    /// The portal calls the order plane with a token signed by the same shared key, as Entra would issue it.
    /// </summary>
    public static IResourceBuilder<DotnetProjectResource> WithLocalOrderPlane(
        this IResourceBuilder<DotnetProjectResource> portal,
        IResourceBuilder<AzureFunctionsProjectResource> orderPlane,
        IConfiguration configuration)
    {
        portal.WithEnvironment("OrderPlane__BaseUrl", orderPlane.GetEndpoint("http"));
        portal.WithEnvironment("OrderPlane__AdminApiClientId", Audience);
        portal.WithEnvironment("OrderPlane__LocalSigningKey", configuration["LocalAdminKey:Key"]!);
        return portal;
    }
}
