using System.Collections;
using System.Globalization;

namespace GrabSimulator;

/// <summary>
/// Reads the command line and runs one command: exit 0 when it went well, 1 when not, 2 for a typo.
/// </summary>
public static class Commands
{
    private const int Done = 0;

    private const int Failed = 1;

    private const int Misused = 2;

    private const int DefaultBurst = 10;

    private const int DefaultPosErrors = 3;

    private const string FirstDayOption = "--first-day";

    private const string RecordOption = "--record";

    private const string DayFormat = "yyyy-MM-dd";

    private const string Usage = """
        Plays Grab against the order plane, one scenario at a time, in any order.

        Commands:
          ready              wake the relay database: ask /health/ready until it answers
          burst [count]      a lunch rush, 10 orders by default
          resend             one new order, sent three times
          edit               an order, edits to 2 and 3 cups, then the 2-cup edit again
          invalid            an order with an add-on, which stays out of the POS
          pos-error [count]  orders the mock POS always fails, 3 by default
          pos-outage on|off  turn the mock POS's outage on or off for customer 1042
          tally              check every recorded order at the mock POS
          clear              start a new record, after the stack restarts
          daily --first-day yyyy-MM-dd --record <file>
                             today's 100 orders for each active merchant

        It runs against the local stack. simulators/demo.ps1 -Target Azure points it at Azure.
        """;

    public static async Task<int> RunAsync(string[] args, TextWriter output)
    {
        if (args.Length == 0)
        {
            output.WriteLine(Usage);
            return Misused;
        }

        string command = args[0].ToLowerInvariant();
        if (command == "help")
        {
            output.WriteLine(Usage);
            return Done;
        }

        Dictionary<string, string?> environment = ReadEnvironment();
        var settings = SimulatorSettings.Load(environment);
        using Scenarios scenarios = new(settings, output);

        try
        {
            return await RunAsync(scenarios, command, args, output, CancellationToken.None);
        }
        catch (SimulatorException exception)
        {
            output.WriteLine(exception.Message);
            return Failed;
        }
        catch (HttpRequestException exception)
        {
            output.WriteLine($"Can't reach the order plane or the mock POS ({exception.Message}). Is the stack running?");
            return Failed;
        }
    }

    private static async Task<int> RunAsync(Scenarios scenarios, string command, string[] args, TextWriter output, CancellationToken cancellationToken)
    {
        switch (command)
        {
            case "ready":
                {
                    bool ready = await scenarios.ReadyAsync(cancellationToken);
                    return ExitCode(ready);
                }

            case "burst":
                {
                    int count = Count(args, DefaultBurst);
                    if (count == 0)
                    {
                        break;
                    }

                    await scenarios.BurstAsync(count, cancellationToken);
                    return Done;
                }

            case "resend":
                await scenarios.ResendAsync(cancellationToken);
                return Done;

            case "edit":
                await scenarios.EditAsync(cancellationToken);
                return Done;

            case "invalid":
                await scenarios.InvalidAsync(cancellationToken);
                return Done;

            case "pos-error":
                {
                    int count = Count(args, DefaultPosErrors);
                    if (count == 0)
                    {
                        break;
                    }

                    await scenarios.PosErrorAsync(count, cancellationToken);
                    return Done;
                }

            case "pos-outage":
                {
                    string state = "";
                    if (args.Length == 2)
                    {
                        state = args[1].ToLowerInvariant();
                    }

                    if (state != "on" && state != "off")
                    {
                        break;
                    }

                    await scenarios.PosOutageAsync(state == "on", cancellationToken);
                    return Done;
                }

            case "tally":
                {
                    TallyResult result = await scenarios.TallyAsync(cancellationToken);
                    if (!result.IsClean)
                    {
                        output.WriteLine("The tally isn't clean: see the lines above.");
                    }

                    return ExitCode(result.IsClean);
                }

            case "daily":
                {
                    string? firstDayText = Option(args, FirstDayOption);
                    string? record = Option(args, RecordOption);
                    bool hasFirstDay = DateOnly.TryParseExact(firstDayText, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly firstDay);
                    if (!hasFirstDay || string.IsNullOrWhiteSpace(record))
                    {
                        break;
                    }

                    await scenarios.DailyAsync(firstDay, record, cancellationToken);
                    return Done;
                }

            case "clear":
                scenarios.Clear();
                return Done;
        }

        output.WriteLine(Usage);
        return Misused;
    }

    /// <summary>
    /// The count after the command, or its default; 0 when it isn't a whole number above 0.
    /// </summary>
    private static int Count(string[] args, int defaultCount)
    {
        if (args.Length < 2)
        {
            return defaultCount;
        }

        bool parsed = int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out int count);
        if (!parsed)
        {
            return 0;
        }

        return count;
    }

    private static string? Option(string[] args, string name)
    {
        int index = Array.IndexOf(args, name);
        if (index < 0 || index + 1 >= args.Length)
        {
            return null;
        }

        return args[index + 1];
    }

    private static int ExitCode(bool wentWell)
    {
        if (wentWell)
        {
            return Done;
        }

        return Failed;
    }

    /// <summary>
    /// Windows doesn't care about the case of a variable's name, so neither does the simulator.
    /// </summary>
    private static Dictionary<string, string?> ReadEnvironment()
    {
        Dictionary<string, string?> environment = new(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            string name = (string)entry.Key;
            environment[name] = (string?)entry.Value;
        }

        return environment;
    }
}
