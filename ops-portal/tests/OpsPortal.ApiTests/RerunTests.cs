using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpsPortal.Api.Clients;
using OpsPortal.Api.Models;
using OpsPortal.Api.Repositories;
using Xunit;

namespace OpsPortal.ApiTests;

/// <summary>Admins re-run one order or a fixed selection; every order is audited, even when the call fails (M4 design).</summary>
public sealed class RerunTests(PortalFactory portal) : IClassFixture<PortalFactory>
{
    private const string RerunPath = "/api/orders/rerun";
    private const string SelectionPath = "/api/orders/rerun-selection?status=FAILED&cause=POS_ERROR";
    private const string FetchSiteHeader = "Sec-Fetch-Site";

    private static readonly DateTimeOffset _now = new(2026, 12, 17, 5, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_reviewer_cant_rerun()
    {
        Fakes fakes = new();
        HttpClient client = Client(fakes, Identity.OtherDirectoryId, Identity.OtherObjectId);

        HttpResponseMessage response = await client.PostAsJsonAsync(RerunPath, Request("1"), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(fakes.OrderPlane.Requests);
    }

    [Fact]
    public async Task A_rerun_another_site_sends_is_refused()
    {
        Fakes fakes = new();
        HttpClient client = AdminClient(fakes);
        client.DefaultRequestHeaders.Remove(FetchSiteHeader);
        client.DefaultRequestHeaders.Add(FetchSiteHeader, "cross-site");

        HttpResponseMessage response = await client.PostAsJsonAsync(RerunPath, Request("1"), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(fakes.OrderPlane.Requests);
    }

    [Fact]
    public async Task A_rerun_without_the_browsers_header_is_refused()
    {
        Fakes fakes = new();
        HttpClient client = AdminClient(fakes);
        client.DefaultRequestHeaders.Remove(FetchSiteHeader);

        HttpResponseMessage response = await client.PostAsJsonAsync(RerunPath, Request("1"), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task An_admin_rerun_reports_each_order_and_audits_it_under_one_batch()
    {
        Fakes fakes = new() { OrderPlane = new FakeOrderPlaneClient { Skip = ["2"] } };

        HttpResponseMessage response = await AdminClient(fakes).PostAsJsonAsync(RerunPath, Request("1", "2"), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        RerunReportDto? report = await response.Content.ReadFromJsonAsync<RerunReportDto>(Ct);
        Assert.NotNull(report);
        Assert.Equal(1, report.Queued);
        Assert.Equal(1, report.Skipped);
        Assert.Equal(2, fakes.Audit.Entries.Count);
        Assert.All(fakes.Audit.Entries, entry => Assert.Equal(report.BatchId, entry.BatchId));
        Assert.All(fakes.Audit.Entries, entry => Assert.Equal(Identity.AdminId, entry.UserId));
        Assert.All(fakes.Audit.Entries, entry => Assert.Equal("ADMIN", entry.UserRole));
        Assert.All(fakes.Audit.Entries, entry => Assert.Equal("RERUN", entry.ActionType));
        AuditEntry queued = fakes.Audit.Entries.Single(entry => entry.PlatformOrderId == "1");
        Assert.Equal("QUEUED", queued.Outcome);
        Assert.Equal((short)1, queued.RerunNumber);
        AuditEntry skipped = fakes.Audit.Entries.Single(entry => entry.PlatformOrderId == "2");
        Assert.Equal("SKIPPED", skipped.Outcome);
        Assert.NotNull(skipped.OutcomeReason);
    }

    [Fact]
    public async Task When_the_order_plane_doesnt_answer_every_order_is_audited_as_failed()
    {
        Fakes fakes = new() { OrderPlane = new FakeOrderPlaneClient { Fails = true } };

        HttpResponseMessage response = await AdminClient(fakes).PostAsJsonAsync(RerunPath, Request("1", "2"), Ct);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Equal(2, fakes.Audit.Entries.Count);
        Assert.All(fakes.Audit.Entries, entry => Assert.Equal("FAILED", entry.Outcome));
        Assert.All(fakes.Audit.Entries, entry => Assert.Null(entry.RerunNumber));
        Assert.All(fakes.Audit.Entries, entry => Assert.NotNull(entry.OutcomeReason));
    }

    [Fact]
    public async Task A_failed_audit_write_still_reports_the_rerun()
    {
        Fakes fakes = new() { Audit = new FakeAuditRepository { FailWrites = true } };

        HttpResponseMessage response = await AdminClient(fakes).PostAsJsonAsync(RerunPath, Request("1"), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task An_empty_list_is_a_bad_request()
    {
        Fakes fakes = new();

        HttpResponseMessage response = await AdminClient(fakes).PostAsJsonAsync(RerunPath, Request(), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_selection_fixes_every_matching_order_with_the_causes_words()
    {
        Fakes fakes = new()
        {
            Relay = new FakeRelayRepository { OrderPage = new OrderListPage([Row("1"), Row("2")], 2) },
        };

        RerunSelectionDto? selection = await AdminClient(fakes).GetFromJsonAsync<RerunSelectionDto>(SelectionPath, Ct);

        Assert.NotNull(selection);
        Assert.Equal(2, selection.Count);
        Assert.Equal("FAILED", selection.Status);
        Assert.Equal("POS_ERROR", selection.Cause.Code);
        Assert.Equal(["1", "2"], selection.Orders.Select(order => order.PlatformOrderId));
        Assert.Equal(100, fakes.Relay.LastOrderFilter?.PageSize);
    }

    [Theory]
    [InlineData("/api/orders/rerun-selection?status=FAILED")]
    [InlineData("/api/orders/rerun-selection?status=REQUIRE_SETUP&cause=POS_KEY_REFUSED")]
    [InlineData("/api/orders/rerun-selection?status=FAILED&status=REJECTED&cause=POS_ERROR")]
    public async Task A_selection_needs_one_rerunnable_status_and_one_cause(string path)
    {
        Fakes fakes = new();

        HttpResponseMessage response = await AdminClient(fakes).GetAsync(path, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_selection_over_the_limit_asks_for_a_shorter_period()
    {
        Fakes fakes = new() { Relay = new FakeRelayRepository { OrderPage = new OrderListPage([Row("1")], 101) } };

        HttpResponseMessage response = await AdminClient(fakes).GetAsync(SelectionPath, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_reviewer_gets_no_selection()
    {
        Fakes fakes = new();
        HttpClient client = Client(fakes, Identity.OtherDirectoryId, Identity.OtherObjectId);

        HttpResponseMessage response = await client.GetAsync(SelectionPath, Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task The_order_panel_shows_a_rerun_orders_audit_without_naming_anyone()
    {
        OrderListRow order = Row("7");
        order.RerunCount = 1;
        Fakes fakes = new() { Relay = new FakeRelayRepository { Order = order } };
        fakes.Audit.Entries.Add(new AuditEntry
        {
            BatchId = Guid.NewGuid(),
            UserId = Identity.AdminId,
            UserRole = "ADMIN",
            ActionType = "RERUN",
            Platform = "grab",
            PlatformOrderId = "7",
            Outcome = "QUEUED",
            RerunNumber = 1,
            CreatedAt = _now,
        });

        string json = await Client(fakes, Identity.OtherDirectoryId, Identity.OtherObjectId).GetStringAsync("/api/orders/grab/7", Ct);

        Assert.Contains("\"reruns\":[{", json);
        Assert.Contains("\"rerunNumber\":1", json);
        Assert.DoesNotContain(Identity.AdminObjectId, json);
    }

    [Fact]
    public async Task An_order_never_rerun_doesnt_read_the_ops_database()
    {
        Fakes fakes = new() { Relay = new FakeRelayRepository { Order = Row("8") } };

        OrderPanelDto? panel = await AdminClient(fakes).GetFromJsonAsync<OrderPanelDto>("/api/orders/grab/8", Ct);

        Assert.NotNull(panel);
        Assert.Empty(panel.Reruns);
        Assert.Equal(0, fakes.Audit.Reads);
    }

    private static RerunOrdersRequestDto Request(params string[] orderIds)
    {
        var orders = orderIds
            .Select(id => new OrderKeyDto("grab", id))
            .ToList();

        return new RerunOrdersRequestDto { Orders = orders };
    }

    private static OrderListRow Row(string orderId)
    {
        return new OrderListRow
        {
            OrderId = long.Parse(orderId),
            Platform = "grab",
            PlatformOrderId = orderId,
            PlatformStoreId = "1-CYNGRUNGSBCCC",
            Status = "FAILED",
            ReasonCode = "POS_ERROR",
            CreatedAt = _now.AddMinutes(-30),
        };
    }

    private HttpClient AdminClient(Fakes fakes)
    {
        HttpClient client = Client(fakes, Identity.AdminDirectoryId, Identity.AdminObjectId);
        client.DefaultRequestHeaders.Add(FetchSiteHeader, "same-origin");
        return client;
    }

    private HttpClient Client(Fakes fakes, string directoryId, string objectId)
    {
        WebApplicationFactory<Program> faked = portal.WithWebHostBuilder(builder => UseFakes(builder, fakes));
        HttpClient client = faked.CreateClient();
        client.DefaultRequestHeaders.Add(Identity.HeaderName, Identity.Header(directoryId, objectId));
        return client;
    }

    private static void UseFakes(IWebHostBuilder builder, Fakes fakes)
    {
        builder.ConfigureTestServices(services => AddFakes(services, fakes));
    }

    private static void AddFakes(IServiceCollection services, Fakes fakes)
    {
        services.AddSingleton<IRelayRepository>(fakes.Relay);
        services.AddSingleton<IAuditRepository>(fakes.Audit);
        services.AddSingleton<IOrderPlaneClient>(fakes.OrderPlane);
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(_now));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Fakes
    {
        public FakeRelayRepository Relay { get; init; } = new();

        public FakeAuditRepository Audit { get; init; } = new();

        public FakeOrderPlaneClient OrderPlane { get; init; } = new();
    }
}
