using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OrderPlane.Functions.Core.Ports;
using Xunit;

namespace OrderPlane.UnitTests.Pos;

/// <summary>
/// The registered POS client makes exactly one call: a redirect is an answer, never followed (ADR-0003 §7).
/// </summary>
public sealed class PosClientSetupTests
{
    [Fact]
    public void The_pos_client_never_follows_a_redirect()
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.AddProcessing();
        using IHost host = builder.Build();

        IHttpMessageHandlerFactory factory = host.Services.GetRequiredService<IHttpMessageHandlerFactory>();
        HttpMessageHandler handler = factory.CreateHandler(nameof(IPos));

        SocketsHttpHandler primary = Assert.IsType<SocketsHttpHandler>(Innermost(handler));
        Assert.False(primary.AllowAutoRedirect);
    }

    private static HttpMessageHandler Innermost(HttpMessageHandler handler)
    {
        HttpMessageHandler current = handler;
        while (current is DelegatingHandler delegating && delegating.InnerHandler is not null)
        {
            current = delegating.InnerHandler;
        }

        return current;
    }
}
