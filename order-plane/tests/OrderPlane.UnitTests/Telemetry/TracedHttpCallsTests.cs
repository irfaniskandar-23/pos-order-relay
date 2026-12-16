using Microsoft.Extensions.Hosting;
using Xunit;

namespace OrderPlane.UnitTests.Telemetry;

/// <summary>Only the app's own calls become spans, never its plumbing: Sentry, token fetches, the Functions host.</summary>
public sealed class TracedHttpCallsTests
{
    [Theory]
    [InlineData("http://127.0.0.1:33709/Settlement/Complete")]
    [InlineData("http://127.0.0.1:43125/Settlement/Abandon")]
    [InlineData("https://o1.ingest.us.sentry.io/api/1/envelope/")]
    [InlineData("http://169.254.255.2:8081/msi/token?api-version=2019-08-01")]
    public void Calls_that_are_not_the_apps_own_are_not_traced(string address)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, address);

        bool traced = TracedHttpCalls.IsTraced(request);

        Assert.False(traced);
    }

    [Theory]
    [InlineData("https://mock-pos-ciy2s6ryc7tp4.azurewebsites.net/orders")]
    [InlineData("http://localhost:5100/orders")]
    public void The_apps_own_calls_are_traced(string address)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, address);

        bool traced = TracedHttpCalls.IsTraced(request);

        Assert.True(traced);
    }
}
