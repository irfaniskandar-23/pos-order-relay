using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace OrderPlane.Functions.Data;

// "Is this a duplicate?" is answered by a unique constraint or index: the code just inserts, and a duplicate
// means "already stored" (data-model.md, Where rules live; ADR-0003 §3).
public static class DuplicateKey
{
    // A UNIQUE constraint raises 2627 and a unique index raises 2601. Both mean the row is already there.
    private const int UniqueConstraint = 2627;
    private const int UniqueIndex = 2601;

    public static bool IsDuplicateKey(this DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: UniqueConstraint or UniqueIndex };
}
