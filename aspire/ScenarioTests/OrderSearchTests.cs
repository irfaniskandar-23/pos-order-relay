using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Aspire.Hosting.Testing;
using Microsoft.Data.SqlClient;
using Xunit;

/// <summary>
/// The portal's search: a short order number repeats across merchants, stores and days, the two IDs never do (OPS-2).
/// </summary>
public class OrderSearchTests(RunningSystem system)
{
    private const string Portal = "ops-portal";

    /// <summary>
    /// FAILED is final, so the sweep never picks a planted order up and changes it.
    /// </summary>
    private const string PlantOrder = """
        INSERT dbo.Orders (Platform, PlatformOrderId, PlatformShortOrderNumber, PlatformStoreId, PosStoreId, PosCustomerId, Status, ReasonCode, AttemptCount, CreatedAt)
        VALUES ('grab', @orderId, @shortNumber, @storeId, @posStoreId, @customerId, 'FAILED', 'POS_ERROR', 3, @createdAt);
        """;

    private static readonly DateTimeOffset _today = DateTimeOffset.UtcNow.AddMinutes(-1);

    private static readonly DateTimeOffset _yesterday = _today.AddDays(-1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_short_number_finds_the_order_received_that_day()
    {
        SearchStore store = await NewStoreAsync(NewMerchant());
        string shortNumber = NewShortNumber();
        string order = await PlantAsync(store, shortNumber, _today);

        IReadOnlyList<string> found = await SearchAsync($"orderId={shortNumber}&merchant={store.CustomerId}&period=today");

        Assert.Equal([order], found);
    }

    [Fact]
    public async Task A_short_number_is_searched_only_on_the_chosen_day()
    {
        SearchStore store = await NewStoreAsync(NewMerchant());
        string shortNumber = NewShortNumber();
        string todays = await PlantAsync(store, shortNumber, _today);
        string yesterdays = await PlantAsync(store, shortNumber, _yesterday);

        IReadOnlyList<string> foundToday = await SearchAsync($"orderId={shortNumber}&merchant={store.CustomerId}&period=today");
        IReadOnlyList<string> foundYesterday = await SearchAsync($"orderId={shortNumber}&merchant={store.CustomerId}&period=yesterday");

        Assert.Equal([todays], foundToday);
        Assert.Equal([yesterdays], foundYesterday);
    }

    [Fact]
    public async Task A_short_number_stays_with_the_chosen_merchant()
    {
        SearchStore first = await NewStoreAsync(NewMerchant());
        SearchStore second = await NewStoreAsync(NewMerchant());
        string shortNumber = NewShortNumber();
        string firstOrder = await PlantAsync(first, shortNumber, _today);
        string secondOrder = await PlantAsync(second, shortNumber, _today);

        IReadOnlyList<string> underFirst = await SearchAsync($"orderId={shortNumber}&merchant={first.CustomerId}&period=today");
        IReadOnlyList<string> underAll = await SearchAsync($"orderId={shortNumber}&period=today");

        string[] bothOrders = [firstOrder, secondOrder];
        Assert.Equal([firstOrder], underFirst);
        Assert.Equal(bothOrders.Order(StringComparer.Ordinal), underAll.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_short_number_keeps_the_chosen_store_and_ignores_the_status()
    {
        int merchant = NewMerchant();
        SearchStore chosen = await NewStoreAsync(merchant);
        SearchStore other = await NewStoreAsync(merchant);
        string shortNumber = NewShortNumber();
        string chosenOrder = await PlantAsync(chosen, shortNumber, _today);
        await PlantAsync(other, shortNumber, _today);

        IReadOnlyList<string> found = await SearchAsync($"orderId={shortNumber}&merchant={merchant}&store={chosen.PosStoreId}&status=COMPLETED&period=today");

        Assert.Equal([chosenOrder], found);
    }

    [Fact]
    public async Task A_platform_order_id_is_found_on_any_day_but_only_under_its_merchant()
    {
        SearchStore store = await NewStoreAsync(NewMerchant());
        string order = await PlantAsync(store, NewShortNumber(), _yesterday);
        int otherMerchant = NewMerchant();
        await NewStoreAsync(otherMerchant);

        IReadOnlyList<string> underItsMerchant = await SearchAsync($"orderId={order}&merchant={store.CustomerId}&period=today");
        IReadOnlyList<string> underAnother = await SearchAsync($"orderId={order}&merchant={otherMerchant}&period=today");

        Assert.Equal([order], underItsMerchant);
        Assert.Empty(underAnother);
    }

    /// <summary>
    /// A merchant of its own per test, inside the POS's customer numbers, clear of the AppHost's keyed customers.
    /// </summary>
    private static int NewMerchant()
    {
        return Random.Shared.Next(5000, 10000);
    }

    private static string NewShortNumber()
    {
        int number = Random.Shared.Next(100_000, 1_000_000);
        return $"GF-{number}";
    }

    private async Task<SearchStore> NewStoreAsync(int customerId)
    {
        var posStoreId = Guid.NewGuid();
        string storeId = await TestStores.AddAsync(system.App, customerId, posStoreId, Ct);
        return new SearchStore(customerId, posStoreId, storeId);
    }

    private async Task<string> PlantAsync(SearchStore store, string shortNumber, DateTimeOffset createdAt)
    {
        string orderId = $"S-{Guid.NewGuid():N}";
        string? connectionString = await system.App.GetConnectionStringAsync("relay", Ct);
        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(Ct);

        await using SqlCommand command = new(PlantOrder, connection);
        command.Parameters.AddWithValue("@orderId", orderId);
        command.Parameters.AddWithValue("@shortNumber", shortNumber);
        command.Parameters.AddWithValue("@storeId", store.StoreId);
        command.Parameters.AddWithValue("@posStoreId", store.PosStoreId);
        command.Parameters.AddWithValue("@customerId", store.CustomerId);
        command.Parameters.AddWithValue("@createdAt", createdAt);
        await command.ExecuteNonQueryAsync(Ct);

        return orderId;
    }

    /// <summary>
    /// The platform order IDs the portal lists for a search, newest first.
    /// </summary>
    private async Task<IReadOnlyList<string>> SearchAsync(string query)
    {
        using HttpClient http = system.App.CreateHttpClient(Portal);
        using HttpResponseMessage response = await http.GetAsync($"/api/orders?{query}&pageSize=50", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        JsonElement items = body.GetProperty("orders").GetProperty("items");
        return items
            .EnumerateArray()
            .Select(PlatformOrderIdOf)
            .ToList();
    }

    private static string PlatformOrderIdOf(JsonElement row)
    {
        return row.GetProperty("platformOrderId").GetString()!;
    }

    private sealed record SearchStore(
        int CustomerId,

        Guid PosStoreId,

        string StoreId
    );
}
