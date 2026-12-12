using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using OpsPortal.Api.Models;
using OpsPortal.Api.Repositories;
using Xunit;

namespace OpsPortal.ApiTests;

/// <summary>
/// The System status bar, with the database and the clock faked (API contract, <c>GET /api/system-status</c>).
/// </summary>
public sealed class SystemStatusTests(PortalFactory portal) : IClassFixture<PortalFactory>
{
    private const string SystemStatusPath = "/api/system-status";

    private static readonly DateTimeOffset _now = new(2026, 12, 12, 5, 5, 0, TimeSpan.Zero);

    private static readonly SystemStatus _status = new()
    {
        LastOrderReceivedAt = new(2026, 12, 12, 5, 2, 10, 120, TimeSpan.Zero),
        LastOrderProcessedAt = null,
        StoresWithPosDown = 1,
    };

    [Fact]
    public async Task A_signed_in_person_sees_the_status_counted_now()
    {
        HttpClient client = FakedPortal().CreateClient();
        string header = Identity.Header(Identity.OtherDirectoryId, Identity.OtherObjectId);
        client.DefaultRequestHeaders.Add(Identity.HeaderName, header);

        SystemStatusDto? status = await client.GetFromJsonAsync<SystemStatusDto>(SystemStatusPath, Ct);

        Assert.NotNull(status);
        Assert.Equal(_now, status.CountedAt);
        Assert.Equal("Asia/Kuala_Lumpur", status.TimeZone);
        Assert.Equal(_status.LastOrderReceivedAt, status.LastOrderReceivedAt);
        Assert.Null(status.LastOrderProcessedAt);
        Assert.Equal(1, status.StoresWithPosDown);
    }

    [Fact]
    public async Task No_identity_gets_401()
    {
        HttpClient client = FakedPortal().CreateClient();

        HttpResponseMessage response = await client.GetAsync(SystemStatusPath, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private WebApplicationFactory<Program> FakedPortal()
    {
        return portal.WithWebHostBuilder(UseFakes);
    }

    private static void UseFakes(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(AddFakes);
    }

    private static void AddFakes(IServiceCollection services)
    {
        services.AddSingleton<IRelayRepository>(new FakeRelayRepository(_status));
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(_now));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}

/// <summary>Answers from memory, so API tests need no database (ADR-0027 §7).</summary>
internal sealed class FakeRelayRepository(SystemStatus status) : IRelayRepository
{
    public Task<SystemStatus> GetSystemStatusAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(status);
    }
}

internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow()
    {
        return now;
    }
}
