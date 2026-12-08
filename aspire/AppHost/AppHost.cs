using Aspire.Hosting.Azure;

IDistributedApplicationBuilder builder = DistributedApplication.CreateBuilder(args);

IResourceBuilder<SqlServerServerResource> sqlServer = builder.AddSqlServer("sql-server");
IResourceBuilder<SqlServerDatabaseResource> relay = sqlServer.AddDatabase("relay");
sqlServer.AddDatabase("ops");

IResourceBuilder<AzureServiceBusResource> serviceBus = builder.AddAzureServiceBus("servicebus")
    .RunAsEmulator(emulator => emulator.WithSqlServer(sqlServer));
serviceBus.AddServiceBusQueue("orders");

builder.AddAzureFunctionsProject("order-plane", "../../order-plane/src/OrderPlane.Functions/OrderPlane.Functions.csproj")
    .WithHttpHealthCheck("/alive")
    .WithLocalOAuth(builder.Configuration)
    .WithReference(relay)
    .WaitFor(relay)
    .WithReference(serviceBus)
    .WaitFor(serviceBus);

builder.AddDotnetProject("ops-portal", "../../ops-portal/src/OpsPortal.Api/OpsPortal.Api.csproj")
    .WithHttpHealthCheck("/health");

builder.AddDotnetProject("mock-pos", "../../simulators/MockPos/MockPos.csproj")
    .WithHttpHealthCheck("/health")
    .WithLocalPos(builder.Configuration);

builder.Build().Run();
