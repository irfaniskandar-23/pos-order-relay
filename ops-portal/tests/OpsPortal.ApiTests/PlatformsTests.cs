using Platforms;
using Xunit;

namespace OpsPortal.ApiTests;

/// <summary>The platforms the relay knows, by their case-sensitive code (ADR-0007).</summary>
public sealed class PlatformsTests
{
    [Fact]
    public void A_known_code_finds_its_platform_and_name()
    {
        bool found = PlatformCodes.TryParse("grab", out Platform platform);

        Assert.True(found);
        Assert.Equal(Platform.Grab, platform);
        Assert.Equal("Grab", PlatformCodes.DisplayNameOf(platform));
        Assert.Equal("grab", PlatformCodes.CodeOf(platform));
    }

    [Theory]
    [InlineData("Grab")]
    [InlineData("foodpanda")]
    [InlineData("0")]
    public void Any_other_code_is_unknown(string code)
    {
        bool found = PlatformCodes.TryParse(code, out _);

        Assert.False(found);
    }
}
