using System.Globalization;
using Microsoft.Data.SqlClient;

namespace DemoData;

/// <summary>
/// The database's used data space against the free 32 GB (ADR-0008, rule 7).
/// </summary>
public sealed record StorageUse(long UsedBytes)
{
    private const long BytesPerGigabyte = 1024L * 1024 * 1024;

    private const long FreeBytes = 32 * BytesPerGigabyte;

    /// <summary>
    /// 80% of the free space, so there's time to act before the database is full.
    /// </summary>
    public const long StopAtBytes = FreeBytes * 80 / 100;

    /// <summary>
    /// Used, not allocated: space freed inside the files is used again.
    /// <see href="https://learn.microsoft.com/azure/azure-sql/database/file-space-manage#understand-types-of-storage-space-for-a-database"/>
    /// </summary>
    private const string UsedBytesQuery = """
        SELECT SUM(CAST(FILEPROPERTY(name, 'SpaceUsed') AS bigint)) * 8192
        FROM   sys.database_files
        WHERE  type_desc = 'ROWS';
        """;

    public bool HasRoom
    {
        get
        {
            return UsedBytes < StopAtBytes;
        }
    }

    public string Describe()
    {
        double used = (double)UsedBytes / BytesPerGigabyte;
        double stopAt = (double)StopAtBytes / BytesPerGigabyte;
        return string.Create(CultureInfo.InvariantCulture, $"The relay database uses {used:F2} GB. Daily orders stop at {stopAt:F1} GB of the free 32 GB.");
    }

    public static async Task<StorageUse> ReadAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        await using SqlCommand command = new(UsedBytesQuery, connection);
        object? used = await command.ExecuteScalarAsync(cancellationToken);
        return new StorageUse((long)used!);
    }
}
