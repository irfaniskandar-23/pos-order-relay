using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using GrabOrders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpsPortal.Api.Models;
using OpsPortal.Api.Repositories;
using Xunit;

namespace OpsPortal.ApiTests;

/// <summary>One order's story for the order panel, with the database and the clock faked (order panel API spec).</summary>
public sealed class OrderPanelTests(PortalFactory portal) : IClassFixture<PortalFactory>
{
    private const string OrderPath = "/api/orders/grab/287038745-CVRQCUC2H57";

    private static readonly DateTimeOffset _now = new(2026, 12, 12, 5, 10, 0, TimeSpan.Zero);

    private static readonly DateTimeOffset _receivedAt = new(2026, 12, 12, 4, 58, 10, TimeSpan.Zero);

    private static readonly OrderListRow _failedOrder = new()
    {
        OrderId = 7,
        Platform = "grab",
        PlatformOrderId = "287038745-CVRQCUC2H57",
        PlatformShortOrderNumber = "GF-571",
        PlatformStoreId = "1-CYNGRUNGSBCCC",
        PosCustomerId = 1042,
        MerchantName = "Demo Merchant Sdn Bhd",
        PosStoreId = Guid.Parse("b1d5c0de-1042-4a11-9d0e-000000000001"),
        StoreName = "Demo Store KL",
        Status = "FAILED",
        ReasonCode = "POS_ERROR",
        AttemptCount = 3,
        CreatedAt = _receivedAt,
    };

    private static readonly OrderTimelineEvent _received = new()
    {
        SourceId = 1,
        EventAt = _receivedAt,
        EventType = "VERSION_RECEIVED",
        Version = 1,
        IsEdit = false,
    };

    private static readonly OrderTimelineEvent _queued = new()
    {
        SourceId = 1000,
        EventAt = _receivedAt,
        EventType = "MESSAGE_QUEUED",
        ProcessingType = "NEW_ORDER",
    };

    private static readonly OrderTimelineEvent _try = new()
    {
        SourceId = 5,
        EventAt = _receivedAt.AddSeconds(3),
        EventType = "RESULT",
        Version = 1,
        PosCall = "ANSWERED",
        PosHttpResponseStatusCode = 503,
        PosCallDurationMs = 2100,
        ResultStatus = "RETRY_SCHEDULED",
        ReasonCode = "POS_ERROR",
        AttemptNumber = 1,
        ErrorDetail = "Customer Aisyah not found",
    };

    private static readonly OrderPayload _payload = new()
    {
        OrderId = 7,
        Version = 1,
        IsEdit = false,
        RawPayload = GrabOrderSamples.NewOrder("287038745-CVRQCUC2H57"),
        CreatedAt = _receivedAt,
    };

    [Fact]
    public async Task An_order_opens_with_its_merchant_reason_and_timeline()
    {
        var repository = new FakeRelayRepository { Order = _failedOrder, Timeline = [_received, _queued, _try] };

        OrderPanelDto? order = await SignedInClient(repository).GetFromJsonAsync<OrderPanelDto>(OrderPath, Ct);

        Assert.NotNull(order);
        Assert.Equal(new OrderLookup("grab", "287038745-CVRQCUC2H57", _now, TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(10)), repository.LastLookup);
        Assert.Equal(7, repository.LastTimelineOrderId);
        Assert.Equal("GF-571", order.ShortNumber);
        Assert.Equal(new OrderMerchantDto(1042, "Demo Merchant Sdn Bhd"), order.Merchant);
        Assert.Equal(new OrderStoreDto("Demo Store KL", "1-CYNGRUNGSBCCC"), order.Store);
        Assert.Equal(3, order.TryCount);
        Assert.NotNull(order.Reason);
        Assert.Equal("The POS returned an error", order.Reason.Title);
        Assert.Equal("engineering", order.Reason.WhoFixes);
        Assert.Equal("rerunNow", order.Reason.Rerun);

        OrderEventDto tryEvent = order.Timeline[2];
        Assert.Equal("try", tryEvent.Type);
        Assert.Equal(1, tryEvent.TryNumber);
        Assert.Equal(503, tryEvent.HttpStatus);
        Assert.Equal("The POS returned an error", tryEvent.ReasonTitle);
    }

    [Fact]
    public async Task An_edited_order_says_which_version_the_POS_has()
    {
        var editedOrder = new OrderListRow
        {
            OrderId = 8,
            Platform = "grab",
            PlatformOrderId = "287038745-CVRQCUC2H57",
            PlatformStoreId = "1-CYNGRUNGSBCCC",
            Status = "QUEUED",
            SyncedVersion = 2,
            CreatedAt = _receivedAt,
        };
        var repository = new FakeRelayRepository { Order = editedOrder, Timeline = [_received] };

        OrderPanelDto? order = await SignedInClient(repository).GetFromJsonAsync<OrderPanelDto>(OrderPath, Ct);

        Assert.NotNull(order);
        Assert.Equal((short)2, order.SyncedVersion);
    }

    [Fact]
    public async Task An_order_the_POS_has_never_had_has_no_synced_version()
    {
        var repository = new FakeRelayRepository { Order = _failedOrder, Timeline = [_received] };

        OrderPanelDto? order = await SignedInClient(repository).GetFromJsonAsync<OrderPanelDto>(OrderPath, Ct);

        Assert.NotNull(order);
        Assert.Null(order.SyncedVersion);
    }

    [Fact]
    public async Task Events_at_the_same_moment_keep_the_order_they_happened_in()
    {
        var repository = new FakeRelayRepository { Order = _failedOrder, Timeline = [_try, _queued, _received] };

        OrderPanelDto? order = await SignedInClient(repository).GetFromJsonAsync<OrderPanelDto>(OrderPath, Ct);

        Assert.NotNull(order);
        Assert.Equal(["received", "queued", "try"], order.Timeline.Select(item => item.Type));
    }

    [Fact]
    public async Task An_event_leaves_out_the_fields_its_type_does_not_have()
    {
        var stopped = new OrderTimelineEvent
        {
            SourceId = 6,
            EventAt = _receivedAt.AddSeconds(3),
            EventType = "RESULT",
            Version = 1,
            PosCall = "NOT_CALLED",
            ResultStatus = "REQUIRE_SETUP",
            ReasonCode = "STORE_NOT_SET_UP",
        };
        var repository = new FakeRelayRepository { Order = _failedOrder, Timeline = [_received, stopped] };

        string json = await SignedInClient(repository).GetStringAsync(OrderPath, Ct);

        using var document = JsonDocument.Parse(json);
        JsonElement received = document.RootElement.GetProperty("timeline")[0];
        JsonElement stoppedEvent = document.RootElement.GetProperty("timeline")[1];
        Assert.Equal("stopped", stoppedEvent.GetProperty("type").GetString());
        Assert.False(stoppedEvent.TryGetProperty("httpStatus", out _));
        Assert.False(stoppedEvent.TryGetProperty("tryNumber", out _));
        Assert.False(received.TryGetProperty("reasonCode", out _));
    }

    [Fact]
    public async Task A_store_not_set_up_has_no_merchant_and_keeps_the_platform_store_id()
    {
        var notSetUp = new OrderListRow
        {
            OrderId = 8,
            Platform = "grab",
            PlatformOrderId = "287038745-CVRQCUC2H57",
            PlatformStoreId = "1-NOTSETUP",
            Status = "REQUIRE_SETUP",
            ReasonCode = "STORE_NOT_SET_UP",
            CreatedAt = _receivedAt,
        };
        var repository = new FakeRelayRepository { Order = notSetUp };

        OrderPanelDto? order = await SignedInClient(repository).GetFromJsonAsync<OrderPanelDto>(OrderPath, Ct);

        Assert.NotNull(order);
        Assert.Null(order.Merchant);
        Assert.Equal(new OrderStoreDto(null, "1-NOTSETUP"), order.Store);
    }

    [Fact]
    public async Task A_reviewer_gets_the_payload_and_the_pos_error_masked()
    {
        var repository = new FakeRelayRepository { Order = _failedOrder, Timeline = [_received, _try], Payloads = [_payload] };

        OrderPanelDto? order = await SignedInClient(repository).GetFromJsonAsync<OrderPanelDto>(OrderPath, Ct);

        Assert.NotNull(order);
        Assert.True(order.IsMasked);
        Assert.Equal(7, repository.LastPayloadsOrderId);
        JsonNode? payload = order.Timeline[0].Payload;
        Assert.NotNull(payload);
        Assert.Equal("287038745-CVRQCUC2H57", (string?)payload["orderID"]);
        Assert.Equal("[masked: 6 chars]", (string?)payload["receiver"]!["name"]);
        Assert.Equal("[masked: 25 chars]", order.Timeline[1].RawError);
    }

    [Fact]
    public async Task An_admin_gets_the_payload_and_the_pos_error_as_they_came()
    {
        var repository = new FakeRelayRepository { Order = _failedOrder, Timeline = [_received, _try], Payloads = [_payload] };

        OrderPanelDto? order = await AdminClient(repository).GetFromJsonAsync<OrderPanelDto>(OrderPath, Ct);

        Assert.NotNull(order);
        Assert.False(order.IsMasked);
        JsonNode? payload = order.Timeline[0].Payload;
        Assert.NotNull(payload);
        Assert.Equal("Aisyah", (string?)payload["receiver"]!["name"]);
        Assert.Equal("Customer Aisyah not found", order.Timeline[1].RawError);
    }

    [Fact]
    public async Task An_unknown_order_gets_a_404_problem()
    {
        HttpResponseMessage response = await SignedInClient(new FakeRelayRepository()).GetAsync(OrderPath, Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        ProblemBody? problem = await response.Content.ReadFromJsonAsync<ProblemBody>(Ct);
        Assert.NotNull(problem);
        Assert.Equal("Order not found", problem.Title);
        Assert.Equal("No grab order has the ID 287038745-CVRQCUC2H57.", problem.Detail);
    }

    [Theory]
    [InlineData("foodpanda")]
    [InlineData("Grab")]
    public async Task An_unknown_platform_gets_a_404_problem_without_a_lookup(string platform)
    {
        var repository = new FakeRelayRepository { Order = _failedOrder };

        HttpResponseMessage response = await SignedInClient(repository).GetAsync($"/api/orders/{platform}/287038745-CVRQCUC2H57", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        ProblemBody? problem = await response.Content.ReadFromJsonAsync<ProblemBody>(Ct);
        Assert.NotNull(problem);
        Assert.Equal("Platform name not found", problem.Title);
        Assert.Equal($"'{platform}' platform does not exist", problem.Detail);
        Assert.Null(repository.LastLookup);
    }

    [Fact]
    public async Task An_order_id_without_a_platform_never_reaches_the_lookup()
    {
        var repository = new FakeRelayRepository { Order = _failedOrder };

        HttpResponseMessage response = await SignedInClient(repository).GetAsync("/api/orders/287038745-CVRQCUC2H57", Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(repository.LastLookup);
    }

    private sealed record ProblemBody(
        string? Title,

        string? Detail
    );

    private HttpClient SignedInClient(FakeRelayRepository repository)
    {
        HttpClient client = FakedPortal(repository).CreateClient();
        string header = Identity.Header(Identity.OtherDirectoryId, Identity.OtherObjectId);
        client.DefaultRequestHeaders.Add(Identity.HeaderName, header);
        return client;
    }

    private HttpClient AdminClient(FakeRelayRepository repository)
    {
        HttpClient client = FakedPortal(repository).CreateClient();
        string header = Identity.Header(Identity.AdminDirectoryId, Identity.AdminObjectId);
        client.DefaultRequestHeaders.Add(Identity.HeaderName, header);
        return client;
    }

    private WebApplicationFactory<Program> FakedPortal(FakeRelayRepository repository)
    {
        return portal.WithWebHostBuilder(builder => UseFakes(builder, repository));
    }

    private static void UseFakes(IWebHostBuilder builder, FakeRelayRepository repository)
    {
        builder.ConfigureTestServices(services => AddFakes(services, repository));
    }

    private static void AddFakes(IServiceCollection services, FakeRelayRepository repository)
    {
        services.AddSingleton<IRelayRepository>(repository);
        services.AddSingleton<IAuditRepository>(new FakeAuditRepository());
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(_now));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
