using Microsoft.Azure.Functions.Worker;
using OrderPlane.Functions.Core.Recovery;

namespace OrderPlane.Functions.Functions.Recovery;

/// <summary>
/// Once a day at 19:00 UTC, 03:00 in Malaysia: after the day's orders, before the next day's (M2 design).
/// <see href="https://learn.microsoft.com/azure/azure-functions/functions-bindings-timer#ncrontab-expressions"/>
/// </summary>
public sealed class DailyFunction(DailyService dailyService)
{
    public const string Name = "DailyFunction";

    private const string Schedule = "0 0 19 * * *";

    [Function(Name)]
    public async Task Run(
        [TimerTrigger(Schedule)] TimerInfo timer,
        CancellationToken cancellationToken)
    {
        await dailyService.RunAsync(cancellationToken);
    }
}
