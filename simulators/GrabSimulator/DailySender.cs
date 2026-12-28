namespace GrabSimulator;

/// <summary>
/// Sends a day's webhooks at a steady pace, trying again as Grab does (daily orders design).
/// </summary>
public sealed class DailySender(GrabClient grab, TimeSpan pace, TimeSpan retryWait, TextWriter output)
{
    private const int MaxTries = 4;

    private const int ReportEvery = 100;

    public async Task<int> SendAsync(IReadOnlyList<DailyOrder> orders, CancellationToken cancellationToken)
    {
        int webhooks = 0;
        for (int index = 0; index < orders.Count; index++)
        {
            foreach (PlannedOrder webhook in orders[index].Webhooks)
            {
                await SendOneAsync(webhook, cancellationToken);
                webhooks++;
                await Task.Delay(pace, cancellationToken);
            }

            int sent = index + 1;
            if (sent % ReportEvery == 0)
            {
                output.WriteLine($"  {sent} of {orders.Count} orders sent");
            }
        }

        return webhooks;
    }

    /// <summary>
    /// Sending again is safe: the order plane saves an order ID once (ADR-0003 §3).
    /// </summary>
    private async Task SendOneAsync(PlannedOrder webhook, CancellationToken cancellationToken)
    {
        for (int tryNumber = 1; ; tryNumber++)
        {
            try
            {
                await grab.SendAsync(webhook, cancellationToken);
                return;
            }
            catch (Exception exception) when (tryNumber < MaxTries && IsWorthRetrying(exception, cancellationToken))
            {
                output.WriteLine($"  {webhook.Details.OrderId}: try {tryNumber} failed ({exception.Message})");
                await Task.Delay(retryWait, cancellationToken);
            }
        }
    }

    private static bool IsWorthRetrying(Exception exception, CancellationToken cancellationToken)
    {
        bool isTimeout = exception is TaskCanceledException && !cancellationToken.IsCancellationRequested;
        return isTimeout || exception is HttpRequestException or SimulatorException;
    }
}
