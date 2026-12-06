using System.Text;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace OrderPlane.Functions.Data;

// The seven order statuses (ADR-0003 §8). Stored as RECEIVED, RETRY_SCHEDULED and so on, and guarded by
// CK_Orders_Status. ProcessingResults.ResultStatus uses the five a result can lead to.
public enum OrderStatus
{
    Received,
    Queued,
    RetryScheduled,
    Completed,
    Rejected,
    RequireSetup,
    Failed,
}

// Why an outbox message was sent (ADR-0003 §4). Guarded by CK_OutboxMessages_ProcessingType.
public enum ProcessingType
{
    NewOrder,
    Edit,
    Retry,
    Rerun,
    SetupRelease,
    Requeue,
    HealthCheck,
}

// Whether a processing result called the POS, and whether it answered. Guarded by CK_ProcessingResults_PosCall.
public enum PosCall
{
    NotCalled,
    Answered,
    NoAnswer,
}

// The one mapping between an enum's C# names and its database codes: RetryScheduled is RETRY_SCHEDULED.
// A test keeps each enum and its CHECK constraint's list equal (ADR-0021, data model tests).
public static class Code<TEnum>
    where TEnum : struct, Enum
{
    private static readonly Dictionary<TEnum, string> _codes =
        Enum.GetValues<TEnum>().ToDictionary(value => value, value => ToCode(value.ToString()));

    private static readonly Dictionary<string, TEnum> _values =
        _codes.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

    public static IReadOnlyCollection<string> All => _codes.Values;

    public static string Of(TEnum value) => _codes[value];

    public static TEnum Parse(string code) => _values[code];

    private static string ToCode(string name)
    {
        var code = new StringBuilder();
        foreach (char letter in name)
        {
            if (char.IsUpper(letter) && code.Length > 0)
            {
                code.Append('_');
            }

            code.Append(char.ToUpperInvariant(letter));
        }

        return code.ToString();
    }
}

// Lets EF Core read and write an enum as its code.
public sealed class CodeConverter<TEnum>() : ValueConverter<TEnum, string>(value => Code<TEnum>.Of(value), code => Code<TEnum>.Parse(code))
    where TEnum : struct, Enum;
