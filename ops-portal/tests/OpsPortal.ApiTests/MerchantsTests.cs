using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using OpsPortal.Api.Repositories;
using Xunit;

namespace OpsPortal.ApiTests;

/// <summary>The merchant and store pickers, with the database faked (API contract, <c>GET /api/merchants</c>).</summary>
public sealed class MerchantsTests(PortalFactory portal) : IClassFixture<PortalFactory>
{
    private const string MerchantsPath = "/api/merchants";

    private static readonly Guid _klStoreId = Guid.Parse("b1d5c0de-0000-0000-0000-000000000001");

    private static readonly Guid _penangStoreId = Guid.Parse("b1d5c0de-0000-0000-0000-000000000002");

    private static readonly Guid _cafeStoreId = Guid.Parse("b1d5c0de-0000-0000-0000-000000000003");

    private static readonly FakeRelayRepository _repository = new()
    {
        Stores =
        [
            new MerchantStore { PosCustomerId = 2001, MerchantName = "Kafe Siti", PosStoreId = _cafeStoreId, StoreName = "Kafe Siti Shah Alam" },
            new MerchantStore { PosCustomerId = 1042, MerchantName = "Iskandar Chicken Wings", PosStoreId = _penangStoreId, StoreName = "Penang" },
            new MerchantStore { PosCustomerId = 1042, MerchantName = "Iskandar Chicken Wings", PosStoreId = _klStoreId, StoreName = "Kuala Lumpur" },
        ],
        StoresWaitingForSetup =
        [
            new StoreWaitingForSetup { Platform = "grab", PlatformStoreId = "ABC123" },
        ],
    };

    [Fact]
    public async Task A_signed_in_person_gets_each_merchant_with_its_stores()
    {
        HttpClient client = FakedPortal().CreateClient();
        string header = Identity.Header(Identity.OtherDirectoryId, Identity.OtherObjectId);
        client.DefaultRequestHeaders.Add(Identity.HeaderName, header);

        string body = await client.GetStringAsync(MerchantsPath, Ct);
        var json = JsonNode.Parse(body);

        Assert.NotNull(json);
        JsonNode? first = json["merchants"]?[0];
        Assert.NotNull(first);
        Assert.Equal(1042, first["merchantId"]?.GetValue<int>());
        Assert.Equal("Iskandar Chicken Wings", first["name"]?.GetValue<string>());
        Assert.Equal("Kuala Lumpur", first["stores"]?[0]?["name"]?.GetValue<string>());
        Assert.Equal(_klStoreId.ToString(), first["stores"]?[0]?["storeId"]?.GetValue<string>());
        Assert.Equal("Penang", first["stores"]?[1]?["name"]?.GetValue<string>());
        Assert.Equal(2001, json["merchants"]?[1]?["merchantId"]?.GetValue<int>());
        Assert.Equal("grab", json["storesWaitingForSetup"]?[0]?["platform"]?.GetValue<string>());
        Assert.Equal("ABC123", json["storesWaitingForSetup"]?[0]?["platformStoreId"]?.GetValue<string>());
    }

    [Fact]
    public async Task No_identity_gets_401()
    {
        HttpClient client = FakedPortal().CreateClient();

        HttpResponseMessage response = await client.GetAsync(MerchantsPath, Ct);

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
        services.AddSingleton<IRelayRepository>(_repository);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
