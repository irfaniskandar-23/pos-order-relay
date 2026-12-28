using System.Data;
using GrabOrders;
using Microsoft.Data.SqlClient;

namespace DemoData;

/// <summary>
/// Adds the demo merchants and stores, for the demo day and the daily orders.
/// </summary>
public static class StoreSetup
{
    private const string Platform = "grab";

    /// <summary>
    /// Setup rows are only added or renamed, never deleted, so running it again changes nothing.
    /// </summary>
    public static async Task AddMissingAsync(SqlConnection connection, SqlTransaction transaction, IReadOnlyList<DemoStore> stores, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (DemoStore store in stores)
        {
            await using SqlCommand command = new("""
                UPDATE dbo.PosCustomers SET Name = @MerchantName, UpdatedAt = @Now
                WHERE  PosCustomerId = @PosCustomerId AND Name <> @MerchantName;
                INSERT dbo.PosCustomers (PosCustomerId, Name, CreatedAt, UpdatedAt)
                SELECT @PosCustomerId, @MerchantName, @Now, @Now
                WHERE  NOT EXISTS (SELECT 1 FROM dbo.PosCustomers WHERE PosCustomerId = @PosCustomerId);

                UPDATE dbo.PosStores SET Name = @StoreName, UpdatedAt = @Now
                WHERE  PosStoreId = @PosStoreId AND Name <> @StoreName;
                INSERT dbo.PosStores (PosStoreId, PosCustomerId, Name, CreatedAt, UpdatedAt)
                SELECT @PosStoreId, @PosCustomerId, @StoreName, @Now, @Now
                WHERE  NOT EXISTS (SELECT 1 FROM dbo.PosStores WHERE PosStoreId = @PosStoreId);

                INSERT dbo.PlatformStores (Platform, PlatformStoreId, PosStoreId, CreatedAt, UpdatedAt)
                SELECT @Platform, @PlatformStoreId, @PosStoreId, @Now, @Now
                WHERE  NOT EXISTS (SELECT 1 FROM dbo.PlatformStores WHERE Platform = @Platform AND PlatformStoreId = @PlatformStoreId);
                """, connection, transaction);
            command.Parameters.Add("@PosCustomerId", SqlDbType.Int).Value = store.PosCustomerId;
            command.Parameters.Add("@MerchantName", SqlDbType.NVarChar, 200).Value = store.MerchantName;
            command.Parameters.Add("@PosStoreId", SqlDbType.UniqueIdentifier).Value = store.PosStoreId;
            command.Parameters.Add("@StoreName", SqlDbType.NVarChar, 200).Value = store.Name;
            command.Parameters.Add("@Platform", SqlDbType.VarChar, 20).Value = Platform;
            command.Parameters.Add("@PlatformStoreId", SqlDbType.VarChar, 64).Value = store.PlatformStoreId;
            SqlParameter time = command.Parameters.Add("@Now", SqlDbType.DateTimeOffset);
            time.Scale = 3;
            time.Value = now;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
