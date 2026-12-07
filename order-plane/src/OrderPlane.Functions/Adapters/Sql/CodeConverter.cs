using System.Text;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace OrderPlane.Functions.Adapters.Sql;

/// <summary>
/// Stores a code enum as the data model's code, <c>RetryScheduled</c> as <c>RETRY_SCHEDULED</c>.
/// <see href="https://learn.microsoft.com/ef/core/modeling/value-conversions"/>
/// </summary>
public sealed class CodeConverter<TEnum>() : ValueConverter<TEnum, string>(value => ToCode(value), code => FromCode(code))
    where TEnum : struct, Enum
{
    public static string ToCode(TEnum value)
    {
        string name = value.ToString();
        StringBuilder code = new();

        for (int index = 0; index < name.Length; index++)
        {
            char letter = name[index];
            if (index > 0 && char.IsUpper(letter))
            {
                code.Append('_');
            }

            code.Append(char.ToUpperInvariant(letter));
        }

        return code.ToString();
    }

    public static TEnum FromCode(string code)
    {
        string name = code.Replace("_", "", StringComparison.Ordinal);
        bool parsed = Enum.TryParse(name, ignoreCase: true, out TEnum value);

        if (!parsed || !Enum.IsDefined(value))
        {
            throw new ArgumentException($"'{code}' isn't a {typeof(TEnum).Name} code.", nameof(code));
        }

        return value;
    }
}
