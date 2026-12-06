using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OrderPlane.Functions.Data;

// The data model's rules that every table repeats, written once (data-model.md, Conventions).
// Every constraint gets the name the data model gives it, so an error names the broken rule.
internal static class Columns
{
    // The database's clock, in UTC, for row timestamps (data-model.md, Times and row timestamps).
    public const string UtcNow = "TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')";

    // A point in time: datetimeoffset(3), and CK_<Table>_<Column>_Utc to keep it in UTC.
    public static PropertyBuilder<TProperty> UtcTime<TEntity, TProperty>(
        this EntityTypeBuilder<TEntity> entity, Expression<Func<TEntity, TProperty>> column)
        where TEntity : class
    {
        PropertyBuilder<TProperty> property = entity.Property(column).HasColumnType("datetimeoffset(3)");
        string name = property.Metadata.Name;
        entity.Check($"{name}_Utc", $"DATEPART(TZOFFSET, {name}) = 0");
        return property;
    }

    // DEFAULT (now) as DF_<Table>_<Column>.
    public static PropertyBuilder<TProperty> DefaultsToNow<TProperty>(this PropertyBuilder<TProperty> property) =>
        property.HasDefaultValueSql(UtcNow, DefaultName(property.Metadata));

    // DEFAULT (value) as DF_<Table>_<Column>.
    public static PropertyBuilder<TProperty> DefaultsTo<TProperty>(this PropertyBuilder<TProperty> property, TProperty value) =>
        property.HasDefaultValue(value, DefaultName(property.Metadata));

    // A CHECK constraint named CK_<Table>_<rule>.
    public static void Check<TEntity>(this EntityTypeBuilder<TEntity> entity, string rule, string sql)
        where TEntity : class =>
        entity.ToTable(table => table.HasCheckConstraint($"CK_{entity.Metadata.GetTableName()}_{rule}", sql));

    // CreatedAt and UpdatedAt, for the setup and breaker tables, whose rows are edited.
    public static void RowTimestamps<TEntity>(
        this EntityTypeBuilder<TEntity> entity,
        Expression<Func<TEntity, DateTimeOffset>> createdAt,
        Expression<Func<TEntity, DateTimeOffset>> updatedAt)
        where TEntity : class
    {
        entity.UtcTime(createdAt).DefaultsToNow();
        entity.UtcTime(updatedAt).DefaultsToNow();
    }

    private static string DefaultName(IMutableProperty property) =>
        $"DF_{((IMutableEntityType)property.DeclaringType).GetTableName()}_{property.Name}";
}
