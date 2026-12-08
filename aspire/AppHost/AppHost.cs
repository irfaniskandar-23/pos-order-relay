using Aspire.Hosting.Azure;
using Aspire.Hosting.Dotnet;

IDistributedApplicationBuilder builder = DistributedApplication.CreateBuilder(args);

IResourceBuilder<SqlServerServerResource> sqlServer = builder.AddSqlServer("sql-server");
IResourceBuilder<SqlServerDatabaseResource> relay = sqlServer.AddDatabase("relay");
sqlServer.AddDatabase("ops");

IResourceBuilder<AzureServiceBusResource> serviceBus = builder.AddAzureServiceBus("servicebus")
    .RunAsEmulator(emulator => emulator.WithSqlServer(sqlServer));
serviceBus.AddServiceBusQueue("orders")
    .WithProperties(UseOrdersQueueSettings);

IResourceBuilder<DotnetProjectResource> mockPos = builder.AddDotnetProject("mock-pos", "../../simulators/MockPos/MockPos.csproj")
    .WithHttpHealthCheck("/health")
    .WithLocalPos(builder.Configuration);

builder.AddAzureFunctionsProject("order-plane", "../../order-plane/src/OrderPlane.Functions/OrderPlane.Functions.csproj")
    .WithHttpHealthCheck("/alive")
    .WithLocalOAuth(builder.Configuration)
    .WithReference(relay)
    .WaitFor(relay)
    .WithReference(serviceBus)
    .WaitFor(serviceBus)
    .WithReference(mockPos)
    .WaitFor(mockPos)
    .WithLocalPosKey(builder.Configuration);

builder.AddDotnetProject("ops-portal", "../../ops-portal/src/OpsPortal.Api/OpsPortal.Api.csproj")
    .WithHttpHealthCheck("/health");

builder.Build().Run();

/// <summary>
/// Set explicitly, not left to the emulator's defaults; Bicep sets the same in Azure (M1.11a design).
/// </summary>
static void UseOrdersQueueSettings(AzureServiceBusQueueResource queue)
{
    queue.LockDuration = TimeSpan.FromMinutes(1);
    queue.MaxDeliveryCount = 10;
}
