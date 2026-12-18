using ErrorCatalog;
using OrderPlane.Functions.Adapters.Sql;
using OrderPlane.Functions.Core.Processing;
using OrderPlane.Functions.Core.Rules;
using Xunit;

namespace OrderPlane.UnitTests.Processing;

/// <summary>
/// The catalog lists exactly the statuses the rules give each reason, so the portal's reason filter fits (ADR-0024 §3).
/// </summary>
public sealed class ReasonStatusesCatalogTests
{
    private const short AttemptLimit = 3;

    private const int DurationMs = 10;

    private static readonly PosAnswer[] _everyKindOfAnswer =
    [
        PosAnswer.Answered(200, 123, null, DurationMs),
        PosAnswer.Answered(201, null, null, DurationMs),
        PosAnswer.Answered(400, null, "bad request", DurationMs),
        PosAnswer.Answered(401, null, null, DurationMs),
        PosAnswer.Answered(403, null, null, DurationMs),
        PosAnswer.Answered(404, null, null, DurationMs),
        PosAnswer.Answered(409, null, null, DurationMs),
        PosAnswer.Answered(422, null, "unprocessable", DurationMs),
        PosAnswer.Answered(429, null, null, DurationMs),
        PosAnswer.Answered(500, null, null, DurationMs),
        PosAnswer.Answered(503, null, null, DurationMs),
        PosAnswer.NoAnswer(timedOut: true, DurationMs),
        PosAnswer.NoAnswer(timedOut: false, DurationMs),
        PosAnswer.NotConnected(DurationMs),
    ];

    private static readonly string[] _statusesWithAReason =
    [
        CodeConverter<OrderStatus>.ToCode(OrderStatus.RetryScheduled),
        CodeConverter<OrderStatus>.ToCode(OrderStatus.Rejected),
        CodeConverter<OrderStatus>.ToCode(OrderStatus.RequireSetup),
        CodeConverter<OrderStatus>.ToCode(OrderStatus.Failed),
    ];

    [Fact]
    public void Each_pos_answer_reason_lists_exactly_the_statuses_the_rules_give_it()
    {
        var catalog = Catalog.Load();
        Dictionary<string, string> given = StatusesTheRulesGive();

        Dictionary<string, string> listed = [];
        foreach (string code in given.Keys)
        {
            CatalogEntry entry = catalog.Find(code);
            listed[code] = Joined(entry.Statuses);
        }

        Assert.Equal(given, listed);
    }

    /// <summary>
    /// Only these statuses carry a reason (data model, <c>CK_Orders_ReasonCode</c>).
    /// </summary>
    [Fact]
    public void Every_listed_status_is_one_that_carries_a_reason()
    {
        var catalog = Catalog.Load();

        IEnumerable<string> listed = catalog.Codes
            .Select(code => catalog.Find(code))
            .SelectMany(entry => entry.Statuses);
        IEnumerable<string> wrong = listed.Except(_statusesWithAReason);

        Assert.Empty(wrong);
    }

    private static Dictionary<string, string> StatusesTheRulesGive()
    {
        Dictionary<string, SortedSet<string>> given = [];
        foreach (PosAnswer answer in _everyKindOfAnswer)
        {
            Decision decision = ResultRules.Decide(answer);
            if (decision.ReasonCode is null)
            {
                continue;
            }

            Decision firstTry = ResultRules.ApplyAttemptLimit(decision, 1, AttemptLimit);
            Decision lastTry = ResultRules.ApplyAttemptLimit(decision, AttemptLimit, AttemptLimit);
            Add(given, decision.ReasonCode, firstTry.Status);
            Add(given, decision.ReasonCode, lastTry.Status);
        }

        Dictionary<string, string> joined = [];
        foreach (KeyValuePair<string, SortedSet<string>> pair in given)
        {
            joined[pair.Key] = Joined(pair.Value);
        }

        return joined;
    }

    private static void Add(Dictionary<string, SortedSet<string>> given, string code, OrderStatus status)
    {
        if (!given.ContainsKey(code))
        {
            given[code] = [];
        }

        string statusCode = CodeConverter<OrderStatus>.ToCode(status);
        given[code].Add(statusCode);
    }

    private static string Joined(IEnumerable<string> statuses)
    {
        IEnumerable<string> sorted = statuses.Order(StringComparer.Ordinal);
        return string.Join(", ", sorted);
    }
}
