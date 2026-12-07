using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OrderPlane.Functions.Adapters.Sql.Tables;

/// <summary>
/// Every time is <c>datetimeoffset(3)</c> in UTC, written by the database's clock (data model: times).
/// </summary>
public static class TimeColumns
{
    public const string Type = "datetimeoffset(3)";

    public const string Now = "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')";

    public static void HasUtcCheck<TRow>(this TableBuilder<TRow> table, string tableName, string column)
        where TRow : class
    {
        table.HasCheckConstraint($"CK_{tableName}_{column}_Utc", $"DATEPART(TZOFFSET, {column}) = 0");
    }
}
