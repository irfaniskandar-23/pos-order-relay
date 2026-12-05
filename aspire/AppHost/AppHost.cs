var builder = DistributedApplication.CreateBuilder(args);

var sqlServer = builder.AddSqlServer("sql-server");
sqlServer.AddDatabase("relay");
sqlServer.AddDatabase("ops");

// The emulator keeps its data in the same SQL Server, so only one runs (M0.2 spec).
var serviceBus = builder.AddAzureServiceBus("service-bus")
    .RunAsEmulator(emulator => emulator.WithSqlServer(sqlServer));
serviceBus.AddServiceBusQueue("orders");

// The Function App's host storage defaults to an Azurite container.
builder.AddAzureFunctionsProject("order-plane", "../../order-plane/src/OrderPlane.Functions/OrderPlane.Functions.csproj");
builder.AddDotnetProject("ops-portal", "../../ops-portal/src/OpsPortal.Api/OpsPortal.Api.csproj")
    .WithHttpHealthCheck("/health");
builder.AddDotnetProject("mock-pos", "../../simulators/MockPos/MockPos.csproj")
    .WithHttpHealthCheck("/health");

builder.Build().Run();
