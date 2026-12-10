using MockPos;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();

builder.Services.AddOptions<MockPosOptions>()
    .BindConfiguration(MockPosOptions.SectionName)
    .Validate(MockPosOptions.HasOdds, "MockPos:Odds must add up to more than 0.")
    .ValidateOnStart();
builder.Services.AddSingleton<OrderBook>();
builder.Services.AddSingleton<OutcomePicker>();
builder.Services.AddSingleton<PosCustomers>();
builder.Services.AddSingleton<FailureSwitches>();

WebApplication app = builder.Build();
app.MapDefaultEndpoints();
app.Use(SwitchKeyCheck.RunAsync);
app.Use(ApiKeyCheck.RunAsync);
app.MapOrders();
app.MapSwitches();

app.Run();