using Microsoft.Extensions.Logging;
using Xunit;

namespace OpsPortal.ApiTests;

/// <summary>Routine library chatter stays out of the logs; its warnings and errors still get through.</summary>
public sealed class NoisyLibraryLogTests(PortalFactory portal) : IClassFixture<PortalFactory>
{
    private const string TokenLibrary = "Azure.Identity";

    private const string SqlTextLog = "Microsoft.EntityFrameworkCore.Database.Command";

    private const string OurOwnCode = "OpsPortal.Api.Services.OrdersService";

    [Theory]
    [InlineData(TokenLibrary)]
    [InlineData(SqlTextLog)]
    public void A_noisy_library_logs_only_warnings_and_errors(string category)
    {
        ILogger logger = LoggerFor(category);

        Assert.False(logger.IsEnabled(LogLevel.Information));
        Assert.True(logger.IsEnabled(LogLevel.Warning));
        Assert.True(logger.IsEnabled(LogLevel.Error));
    }

    [Fact]
    public void Our_own_information_logs_still_get_through()
    {
        ILogger logger = LoggerFor(OurOwnCode);

        Assert.True(logger.IsEnabled(LogLevel.Information));
    }

    private ILogger LoggerFor(string category)
    {
        ILoggerFactory factory = portal.Services.GetRequiredService<ILoggerFactory>();
        return factory.CreateLogger(category);
    }
}
