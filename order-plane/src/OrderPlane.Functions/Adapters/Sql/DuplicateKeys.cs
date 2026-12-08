using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace OrderPlane.Functions.Adapters.Sql;

/// <summary>
/// Errors 2627 and 2601 mean "already stored" (data model: where rules live).
/// <see href="https://learn.microsoft.com/sql/relational-databases/errors-events/database-engine-events-and-errors-2000-to-2999"/>
/// </summary>
internal static class DuplicateKeys
{
    private const int UniqueConstraintViolation = 2627;
    private const int UniqueIndexViolation = 2601;

    /// <summary>
    /// True only for the named key, so a different duplicate still fails loudly.
    /// </summary>
    public static bool IsDuplicateOf(DbUpdateException exception, string keyName)
    {
        if (exception.InnerException is not SqlException sqlError)
        {
            return false;
        }

        bool isDuplicate = sqlError.Number == UniqueConstraintViolation || sqlError.Number == UniqueIndexViolation;
        return isDuplicate && sqlError.Message.Contains(keyName, StringComparison.Ordinal);
    }
}
