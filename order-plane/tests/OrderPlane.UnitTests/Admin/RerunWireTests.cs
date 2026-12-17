using System.Net.Http.Json;
using System.Text.Json;
using AdminApi;
using Xunit;

namespace OrderPlane.UnitTests.Admin;

/// <summary>
/// The portal sends with the web's camelCase names; the function reads with the default options. Both must agree.
/// </summary>
public class RerunWireTests
{
    [Fact]
    public async Task A_request_the_portal_sends_is_read_by_the_function()
    {
        RerunRequestDto sent = new([new OrderRefDto("grab", "A-1")]);
        using var content = JsonContent.Create(sent);
        string json = await content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        RerunRequestDto? read = JsonSerializer.Deserialize<RerunRequestDto>(json);

        Assert.NotNull(read);
        Assert.NotNull(read.Orders);
        OrderRefDto order = Assert.Single(read.Orders);
        Assert.Equal("grab", order.Platform);
        Assert.Equal("A-1", order.PlatformOrderId);
    }
}
