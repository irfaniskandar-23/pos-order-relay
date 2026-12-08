using Microsoft.Extensions.Options;
using PosApi;

namespace MockPos;

/// <summary>
/// Rolls the dice for a create or an update, unless an item code forces the outcome (M1.9 design).
/// </summary>
public sealed class OutcomePicker(IOptions<MockPosOptions> options)
{
    private const string ForcedError = "mock-pos-error";

    private const string ForcedTimeout = "mock-pos-timeout";

    public Outcome Pick(PosOrderRequestDto order)
    {
        if (order.Lines.Any(line => line.ItemCode == ForcedError))
        {
            return Outcome.Error;
        }

        if (order.Lines.Any(line => line.ItemCode == ForcedTimeout))
        {
            return Outcome.Timeout;
        }

        return Roll(options.Value.Odds);
    }

    private static Outcome Roll(OddsOptions odds)
    {
        int roll = Random.Shared.Next(odds.TotalWeight());
        if (roll < odds.Success)
        {
            return Outcome.Success;
        }

        if (roll < odds.Success + odds.Error)
        {
            return Outcome.Error;
        }

        return Outcome.Timeout;
    }
}