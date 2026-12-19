using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using OpsPortal.Api.Models;
using OpsPortal.Api.Repositories;
using Xunit;

namespace OpsPortal.ApiTests;

/// <summary>The cards and the table, with the database and the clock faked (API contract, <c>GET /api/orders</c>).</summary>
public sealed class OrdersTests(PortalFactory portal) : IClassFixture<PortalFactory>
{
    private const string OrdersPath = "/api/orders";

    private static readonly DateTimeOffset _now = new(2026, 12, 12, 5, 5, 0, TimeSpan.Zero);

    private static readonly Guid _klStoreId = Guid.Parse("b1d5c0de-0000-0000-0000-000000000001");

    private static readonly Guid _penangStoreId = Guid.Parse("b1d5c0de-0000-0000-0000-000000000002");

    private static readonly OrderListRow _failedOrder = new()
    {
        OrderId = 7,
        Platform = "grab",
        PlatformOrderId = "287038745-CVRQCUC2H57",
        PlatformShortOrderNumber = "GF-571",
        PlatformStoreId = "ABC123",
        MerchantName = "Kopi Kita",
        StoreName = "Demo Store KL",
        Status = "FAILED",
        ReasonCode = "POS_ERROR",
        CreatedAt = new(2026, 12, 12, 4, 58, 10, 120, TimeSpan.Zero),
    };

    private static readonly OrderCount[] _counts =
    [
        new(_klStoreId, "Demo Store KL", "COMPLETED", false, 10),
        new(_klStoreId, "Demo Store KL", "FAILED", false, 3),
        new(_klStoreId, "Demo Store KL", "RECEIVED", true, 2),
        new(_klStoreId, "Demo Store KL", "RECEIVED", false, 1),
        new(_penangStoreId, "Penang", "REJECTED", false, 1),
        new(_penangStoreId, "Penang", "RETRY_SCHEDULED", false, 4),
        new(null, null, "REQUIRE_SETUP", false, 2),
    ];

    [Fact]
    public async Task Today_runs_from_Malaysian_midnight_with_cards_and_one_page()
    {
        var repository = new FakeRelayRepository { OrderPage = new([_failedOrder], 31), OrderCounts = _counts };

        OrdersDto? orders = await SignedInClient(repository).GetFromJsonAsync<OrdersDto>(OrdersPath, Ct);

        Assert.NotNull(orders);
        Assert.Equal(_now, orders.CountedAt);
        Assert.Equal(new DateTimeOffset(2026, 12, 11, 16, 0, 0, TimeSpan.Zero), orders.Filters.From);
        Assert.Equal(new DateTimeOffset(2026, 12, 12, 16, 0, 0, TimeSpan.Zero), orders.Filters.To);
        Assert.Equal(new OrderCardsDto(23, 10, 8, 2, 4, 1, orders.Cards.StoresNeedingAttention), orders.Cards);
        Assert.Equal([new(_klStoreId, "Demo Store KL", 5), new(_penangStoreId, "Penang", 1)], orders.Cards.StoresNeedingAttention);
        Assert.Equal(10, orders.Orders.PageSize);
        Assert.Equal(4, orders.Orders.TotalPages);
        Assert.Equal("GF-571", orders.Orders.Items[0].ShortNumber);
        Assert.Equal("Kopi Kita", orders.Orders.Items[0].MerchantName);
        Assert.Equal("The POS returned an error", orders.Orders.Items[0].ReasonTitle);
        Assert.Null(orders.LatestDayWithOrders);
    }

    [Fact]
    public async Task A_reason_missing_from_the_catalog_shows_as_unclassified()
    {
        var row = new OrderListRow { Status = "FAILED", ReasonCode = "NOT_A_CODE" };
        var repository = new FakeRelayRepository { OrderPage = new([row], 1) };

        OrdersDto? orders = await SignedInClient(repository).GetFromJsonAsync<OrdersDto>(OrdersPath, Ct);

        Assert.NotNull(orders);
        Assert.Equal("NOT_A_CODE", orders.Orders.Items[0].ReasonCode);
        Assert.Equal("Unclassified", orders.Orders.Items[0].ReasonTitle);
    }

    [Fact]
    public async Task An_order_with_no_reason_has_no_title()
    {
        var row = new OrderListRow { Status = "COMPLETED" };
        var repository = new FakeRelayRepository { OrderPage = new([row], 1) };

        OrdersDto? orders = await SignedInClient(repository).GetFromJsonAsync<OrdersDto>(OrdersPath, Ct);

        Assert.NotNull(orders);
        Assert.Null(orders.Orders.Items[0].ReasonTitle);
    }

    [Fact]
    public async Task A_date_replaces_the_period()
    {
        var repository = new FakeRelayRepository();

        OrdersDto? orders = await SignedInClient(repository).GetFromJsonAsync<OrdersDto>($"{OrdersPath}?period=last7Days&date=2026-12-01", Ct);

        Assert.NotNull(orders);
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 16, 0, 0, TimeSpan.Zero), orders.Filters.From);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 16, 0, 0, TimeSpan.Zero), orders.Filters.To);
    }

    [Fact]
    public async Task Several_statuses_mean_any_of_them()
    {
        var repository = new FakeRelayRepository();

        await SignedInClient(repository).GetFromJsonAsync<OrdersDto>($"{OrdersPath}?status=needsAttention&status=processing&status=COMPLETED", Ct);

        StatusFilter? status = repository.LastOrderFilter?.Status;
        Assert.NotNull(status);
        Assert.Equal(["FAILED", "REJECTED", "REQUIRE_SETUP", "COMPLETED"], status.AnyOf);
        Assert.Equal(["RECEIVED", "QUEUED"], status.NotStuckOf);
        Assert.True(status.Stuck);
    }

    [Fact]
    public async Task A_number_searches_the_POS_order_number_too()
    {
        var repository = new FakeRelayRepository();

        await SignedInClient(repository).GetFromJsonAsync<OrdersDto>($"{OrdersPath}?orderId=5001", Ct);

        Assert.Equal("5001", repository.LastOrderFilter?.OrderId);
        Assert.Equal(5001, repository.LastOrderFilter?.PosOrderId);
    }

    [Fact]
    public async Task An_empty_period_points_to_the_latest_day_with_orders()
    {
        var repository = new FakeRelayRepository { LatestOrderAt = new DateTimeOffset(2026, 12, 9, 17, 30, 0, TimeSpan.Zero) };

        OrdersDto? orders = await SignedInClient(repository).GetFromJsonAsync<OrdersDto>(OrdersPath, Ct);

        Assert.NotNull(orders);
        Assert.Equal(new DateOnly(2026, 12, 10), orders.LatestDayWithOrders);
    }

    [Fact]
    public async Task A_platform_filters_on_its_own()
    {
        var repository = new FakeRelayRepository();

        HttpResponseMessage response = await SignedInClient(repository).GetAsync($"{OrdersPath}?platform=grab", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("grab", repository.LastOrderFilter?.Scope.Platform);
        Assert.Null(repository.LastOrderFilter?.Scope.PlatformStoreId);
    }

    [Theory]
    [InlineData("?pageSize=101")]
    [InlineData("?page=0")]
    [InlineData("?period=nextWeek")]
    [InlineData("?status=OOPS")]
    [InlineData("?merchant=abc")]
    [InlineData("?store=b1d5c0de-0000-0000-0000-000000000001")]
    [InlineData("?platform=grab&platformStoreId=ABC123")]
    [InlineData("?merchant=notSetUp&platformStoreId=ABC123")]
    public async Task A_badly_formed_filter_gets_a_400(string query)
    {
        HttpResponseMessage response = await SignedInClient(new FakeRelayRepository()).GetAsync(OrdersPath + query, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task No_identity_gets_401()
    {
        HttpClient client = FakedPortal(new FakeRelayRepository()).CreateClient();

        HttpResponseMessage response = await client.GetAsync(OrdersPath, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private HttpClient SignedInClient(FakeRelayRepository repository)
    {
        HttpClient client = FakedPortal(repository).CreateClient();
        string header = Identity.Header(Identity.OtherDirectoryId, Identity.OtherObjectId);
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
