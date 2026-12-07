using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.UnitTests.Sql;

/// <summary>
/// A code enum is stored as the data model's code, such as <c>RETRY_SCHEDULED</c>.
/// </summary>
public sealed class CodeConverterTests
{
    [Theory]
    [InlineData(OrderStatus.RetryScheduled, "RETRY_SCHEDULED")]
    [InlineData(OrderStatus.Received, "RECEIVED")]
    [InlineData(ProcessingType.HealthCheck, "HEALTH_CHECK")]
    [InlineData(PosCall.NoAnswer, "NO_ANSWER")]
    public void A_value_becomes_its_code_and_back<TEnum>(TEnum value, string code) where TEnum : struct, Enum
    {
        Assert.Equal(code, CodeConverter<TEnum>.ToCode(value));
        Assert.Equal(value, CodeConverter<TEnum>.FromCode(code));
    }

    [Fact]
    public void An_unknown_code_throws()
    {
        Assert.Throws<ArgumentException>(() => CodeConverter<OrderStatus>.FromCode("COMPLETE"));
    }
}
