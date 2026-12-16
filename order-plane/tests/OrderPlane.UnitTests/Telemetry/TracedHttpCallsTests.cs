using Microsoft.Extensions.Hosting;
using Xunit;

namespace OrderPlane.UnitTests.Telemetry;

/// <summary>Only the app's own calls become spans; the worker's calls to its host and Sentry don't.</summary>
public sealed class TracedHttpCallsTests
{
    [Theory]
    [InlineData("http://127.0.0.1:33709/Settlement/Complete")]
    [InlineData("http://127.0.0.1:43125/Settlement/Abandon")]
    [InlineData("https://o1.ingest.us.sentry.io/api/1/envelope/")]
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
