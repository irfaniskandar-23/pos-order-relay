using System.Diagnostics;
using PosApi;

namespace GrabSimulator;

/// <summary>
/// Checks every recorded order at the mock POS: in it with its newest edit, or kept out (SM-2).
/// </summary>
public sealed class Tally(OrderRecord record, MockPosClient mockPos, TimeSpan wait, TextWriter output)
{
    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(5);

    public async Task<TallyResult> RunAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<SentOrder> webhooks = await record.ReadAsync(cancellationToken);
        output.WriteLine($"Record:        {record.Path}");

        var orders = webhooks
            .GroupBy(OrderIdOf)
            .Select(Newest)
            .ToList();
        var shouldArrive = orders
            .Where(ShouldReachPos)
            .ToList();
        var keptOut = orders
            .Where(StaysOut)
            .ToList();

        List<SentOrder> waiting = await WaitForPosAsync(shouldArrive, cancellationToken);
        int oldVersion = await CountInPosAsync(waiting, cancellationToken);
        int lost = waiting.Count - oldVersion;
        int wronglyInPos = await CountInPosAsync(keptOut, cancellationToken);
        int inPos = shouldArrive.Count - waiting.Count;

        TallyResult result = new(orders.Count, webhooks.Count, shouldArrive.Count, inPos, oldVersion, lost, keptOut.Count, wronglyInPos);
        Print(result, keptOut);
        return result;
    }

    /// <summary>
    /// Asks again every 5 seconds for the orders still missing, until none are or time runs out.
    /// </summary>
    private async Task<List<SentOrder>> WaitForPosAsync(List<SentOrder> orders, CancellationToken cancellationToken)
    {
        int minutes = (int)wait.TotalMinutes;
        string count = Words.Counted(orders.Count, "order", "orders");
        output.WriteLine($"Waiting up to {minutes} min for {count} to reach the POS.");
        var timer = Stopwatch.StartNew();
        List<SentOrder> waiting = orders;
        int lastCount = -1;

        while (true)
        {
            waiting = await StillWaitingAsync(waiting, cancellationToken);
            if (waiting.Count == 0 || timer.Elapsed >= wait)
            {
                return waiting;
            }

            if (waiting.Count != lastCount)
            {
                int arrived = orders.Count - waiting.Count;
                output.WriteLine($"  {arrived} of {orders.Count} in the POS so far.");
                lastCount = waiting.Count;
            }

            await Task.Delay(_interval, cancellationToken);
        }
    }

    private async Task<List<SentOrder>> StillWaitingAsync(List<SentOrder> orders, CancellationToken cancellationToken)
    {
        List<SentOrder> waiting = [];
        foreach (SentOrder order in orders)
        {
            PosOrderDto? found = await mockPos.FindAsync(order.OrderId, cancellationToken);
            if (!HoldsNewest(found, order))
            {
                waiting.Add(order);
            }
        }

        return waiting;
    }

    private async Task<int> CountInPosAsync(List<SentOrder> orders, CancellationToken cancellationToken)
    {
        int count = 0;
        foreach (SentOrder order in orders)
        {
            PosOrderDto? found = await mockPos.FindAsync(order.OrderId, cancellationToken);
            if (found is not null)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// The POS holds the same items and quantities as the order's newest version.
    /// </summary>
    private static bool HoldsNewest(PosOrderDto? found, SentOrder order)
    {
        if (found is null)
        {
            return false;
        }

        var held = found.Lines
            .Select(LineText)
            .Order(StringComparer.Ordinal)
            .ToList();
        var expected = order.Lines
            .Select(LineText)
            .Order(StringComparer.Ordinal)
            .ToList();

        return held.SequenceEqual(expected);
    }

    private void Print(TallyResult result, List<SentOrder> keptOut)
    {
        int resendsAndEdits = result.Webhooks - result.OrdersSent;
        string webhooks = Words.Counted(result.Webhooks, "webhook", "webhooks");
        output.WriteLine($"Orders sent:   {result.OrdersSent} ({webhooks}, {resendsAndEdits} of them resends and edits)");

        string inPos = $"{result.InPos} of {result.ExpectedInPos}, each once";
        if (result.OldVersion == 0)
        {
            inPos += "; edited orders hold their newest edit";
        }

        output.WriteLine($"In the POS:    {inPos}");

        if (result.OldVersion > 0)
        {
            output.WriteLine($"Old edit:      {result.OldVersion} still hold an older edit");
        }

        output.WriteLine($"Kept out:      {result.KeptOut} on purpose{KeptOutReasons(keptOut)}");

        if (result.WronglyInPos > 0)
        {
            output.WriteLine($"Let through:   {result.WronglyInPos} meant to stay out reached the POS");
        }

        output.WriteLine($"Lost:          {result.Lost}");
    }

    /// <summary>
    /// For example " (1 invalid, 3 pos-error): the ops page shows each with its reason".
    /// </summary>
    private static string KeptOutReasons(List<SentOrder> keptOut)
    {
        if (keptOut.Count == 0)
        {
            return "";
        }

        IEnumerable<string> counts = keptOut
            .GroupBy(ScenarioOf)
            .Select(ScenarioCount);
        string reasons = string.Join(", ", counts);
        return $" ({reasons}): the ops page shows each with its reason";
    }

    private static string ScenarioCount(IGrouping<string, SentOrder> group)
    {
        return $"{group.Count()} {group.Key}";
    }

    private static string LineText(PosOrderLineDto line)
    {
        return $"{line.ItemCode} x{line.Quantity}";
    }

    private static string LineText(PosLine line)
    {
        return $"{line.ItemCode} x{line.Quantity}";
    }

    private static string OrderIdOf(SentOrder order)
    {
        return order.OrderId;
    }

    private static string ScenarioOf(SentOrder order)
    {
        return order.Scenario;
    }

    /// <summary>
    /// The last webhook recorded for an order says what the POS should hold now.
    /// </summary>
    private static SentOrder Newest(IGrouping<string, SentOrder> webhooks)
    {
        return webhooks.Last();
    }

    private static bool ShouldReachPos(SentOrder order)
    {
        return order.ShouldReachPos;
    }

    private static bool StaysOut(SentOrder order)
    {
        return !order.ShouldReachPos;
    }
}
