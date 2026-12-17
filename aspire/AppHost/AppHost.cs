using Aspire.Hosting.Azure;
using Aspire.Hosting.Dotnet;

IDistributedApplicationBuilder builder = DistributedApplication.CreateBuilder(args);

IResourceBuilder<SqlServerServerResource> sqlServer = builder.AddSqlServer("sql-server");
IResourceBuilder<SqlServerDatabaseResource> relay = sqlServer.AddDatabase("relay");
IResourceBuilder<SqlServerDatabaseResource> ops = sqlServer.AddDatabase("ops");

IResourceBuilder<AzureServiceBusResource> serviceBus = builder.AddAzureServiceBus("servicebus")
    .RunAsEmulator(emulator => emulator.WithSqlServer(sqlServer));
serviceBus.AddServiceBusQueue("orders")
    .WithProperties(UseOrdersQueueSettings);
serviceBus.AddServiceBusQueue("daily-check-alerts")
    .WithProperties(UseAlertQueueSettings);

IResourceBuilder<DotnetProjectResource> mockPos = builder.AddDotnetProject("mock-pos", "../../simulators/MockPos/MockPos.csproj")
    .WithHttpHealthCheck("/health")
    .WithLocalPos(builder.Configuration);

IResourceBuilder<AzureFunctionsProjectResource> orderPlane = builder.AddAzureFunctionsProject("order-plane", "../../order-plane/src/OrderPlane.Functions/OrderPlane.Functions.csproj")
    .WithHttpHealthCheck("/alive")
    .WithLocalOAuth(builder.Configuration)
    .WithReference(relay)
    .WaitFor(relay)
    .WithReference(serviceBus)
    .WaitFor(serviceBus)
    .WithReference(mockPos)
    .WaitFor(mockPos)
    .WithLocalPosKey(builder.Configuration)
    .WithLocalAdminDoor(builder.Configuration);

builder.AddDotnetProject("ops-portal", "../../ops-portal/src/OpsPortal.Api/OpsPortal.Api.csproj")
    .WithHttpHealthCheck("/health")
    .WithReference(relay)
    .WaitFor(relay)
    .WithReference(ops)
    .WaitFor(ops)
    .WithLocalOrderPlane(orderPlane, builder.Configuration);

builder.AddDotnetProject("demo-data", "../../simulators/DemoData/DemoData.csproj")
    .WithReference(relay)
    .WaitFor(orderPlane)
    .WithExplicitStart();

builder.Build().Run();

/// <summary>
/// Set explicitly, not left to the emulator's defaults; Bicep sets the same in Azure (M1.11a design).
/// </summary>
static void UseOrdersQueueSettings(AzureServiceBusQueueResource queue)
{
    queue.LockDuration = TimeSpan.FromMinutes(1);
    queue.MaxDeliveryCount = 10;
}

/// <summary>
/// In Azure an alert message lives 12 hours (Bicep); the emulator allows at most 1 hour.
/// <see href="https://learn.microsoft.com/azure/service-bus-messaging/overview-emulator#usage-quotas"/>
/// </summary>
static void UseAlertQueueSettings(AzureServiceBusQueueResource queue)
{
    queue.DefaultMessageTimeToLive = TimeSpan.FromHours(1);
}
