using System.Text.RegularExpressions;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Core.Outbox;
using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.IntegrationTests;

/// <summary>
/// Each code enum and its <c>CHECK</c> list the same codes, so they can't drift apart (ADR-0021).
/// </summary>
public sealed class CodeChecksTests(RelayDatabase database)
{
    public static TheoryData<string, string[]> Checks { get; } = new()
    {
        { "CK_Orders_Status", CodesOf<OrderStatus>() },
        { "CK_OutboxMessages_ProcessingType", CodesOf<ProcessingType>() },
        { "CK_ProcessingResults_PosCall", CodesOf<PosCall>() },
        { "CK_ProcessingResults_ResultStatus", CodesOf(OrderStatus.RetryScheduled, OrderStatus.Completed, OrderStatus.Rejected, OrderStatus.RequireSetup, OrderStatus.Failed) },
    };

    [Theory]
    [MemberData(nameof(Checks))]
    public async Task A_check_lists_exactly_the_enums_codes(string check, string[] codes)
    {
        string definition = await database.ReadCheckAsync(check);

        MatchCollection literals = Regex.Matches(definition, "'([A-Z_]+)'");
        string[] found = [.. literals.Select(literal => literal.Groups[1].Value).Distinct().Order(StringComparer.Ordinal)];
        string[] expected = [.. codes.Order(StringComparer.Ordinal)];
        Assert.Equal(expected, found);
    }

    private static string[] CodesOf<TEnum>(params TEnum[] values) where TEnum : struct, Enum
    {
        TEnum[] chosen = values;
        if (chosen.Length == 0)
        {
            chosen = Enum.GetValues<TEnum>();
        }

        return [.. chosen.Select(CodeConverter<TEnum>.ToCode)];
    }
}
