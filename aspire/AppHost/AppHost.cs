using System.Security.Cryptography;
using System.Text;
using Aspire.Hosting.Azure;

IDistributedApplicationBuilder builder = DistributedApplication.CreateBuilder(args);

IResourceBuilder<SqlServerServerResource> sqlServer = builder.AddSqlServer("sql-server");
sqlServer.AddDatabase("relay");
sqlServer.AddDatabase("ops");

// The emulator keeps its data in the same SQL Server, so only one runs (M0.2 spec).
IResourceBuilder<AzureServiceBusResource> serviceBus = builder.AddAzureServiceBus("service-bus")
    .RunAsEmulator(emulator => emulator.WithSqlServer(sqlServer));
serviceBus.AddServiceBusQueue("orders");

// Grab's tokens on a laptop (ADR-0022 §1, "Running locally"). The simulator is the one OAuth client. Its
// secret is made for each run unless Simulator:ClientSecret is configured (the tests pass their own),
// and the order plane gets only its hash, as it does live.
string simulatorSecret = builder.Configuration["Simulator:ClientSecret"] ?? RandomNumberGenerator.GetHexString(32, lowercase: true);
string simulatorSecretHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(simulatorSecret)));

// The Function App's host storage defaults to an Azurite container. It has no /health
// until /health/ready (ADR-0022 §4), so Aspire waits for its alive check instead.
IResourceBuilder<AzureFunctionsProjectResource> orderPlane = builder
    .AddAzureFunctionsProject("order-plane", "../../order-plane/src/OrderPlane.Functions/OrderPlane.Functions.csproj")
    .WithHttpHealthCheck("/alive");
orderPlane
    .WithEnvironment("Tokens__Issuer", orderPlane.GetEndpoint("http"))
    .WithEnvironment("Tokens__Audience", "order-plane-webhooks")
    .WithEnvironment("OAuthClients__simulator__Platform", "grab")
    .WithEnvironment("OAuthClients__simulator__SecretHash", simulatorSecretHash)
    .WithEnvironment("OAuthClients__simulator__AllowedScopes", "food.partner_api");

builder.AddDotnetProject("ops-portal", "../../ops-portal/src/OpsPortal.Api/OpsPortal.Api.csproj")
    .WithHttpHealthCheck("/health");
builder.AddDotnetProject("mock-pos", "../../simulators/MockPos/MockPos.csproj")
    .WithHttpHealthCheck("/health");

builder.Build().Run();
