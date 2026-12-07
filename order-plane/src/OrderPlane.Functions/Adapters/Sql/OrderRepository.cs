using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using OrderPlane.Functions.Adapters.Sql.Tables;
using OrderPlane.Functions.Core.Ingest;
using OrderPlane.Functions.Core.Ports;
using OrderPlane.Functions.Core.Rules;

namespace OrderPlane.Functions.Adapters.Sql;

/// <summary>
/// An order and its versions (ADR-0026 §1). It never commits: the unit of work does.
/// </summary>
public sealed class OrderRepository(RelayDbContext context) : IOrderRepository
{
    private const string OrderKey = "UQ_Orders_PlatformOrderId_Platform";
    private const string PayloadKey = "UQ_OrderVersions_OrderId_PayloadHash";

    /// <summary>
    /// Reason and next try are cleared together; the time moves only with the status (data model: Orders).
    /// </summary>
    private const string RestartForEditSql = $$"""
        UPDATE dbo.Orders
        SET StatusChangedAt = CASE WHEN Status <> 'RECEIVED' THEN {{TimeColumns.Now}} ELSE StatusChangedAt END,
            Status = 'RECEIVED',
            ReasonCode = NULL,
            NextTryAt = NULL,
            AttemptCount = 0
        WHERE PlatformOrderId = @platformOrderId AND Platform = @platform
        """;

    public async Task<long> AddOrderAsync(string platform, InboundEnvelope envelope, string rawPayload, CancellationToken cancellationToken)
    {
        Order order = new()
        {
            Platform = platform,
            PlatformOrderId = envelope.PlatformOrderId,
            PlatformShortOrderNumber = envelope.PlatformShortOrderNumber,
            PlatformStoreId = envelope.PlatformStoreId,
            Status = OrderStatus.Received,
        };
        context.Orders.Add(order);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DuplicateKeys.IsDuplicateOf(exception, OrderKey))
        {
            throw new OrderAlreadyStoredException(exception);
        }

        OrderVersion version = new()
        {
            OrderId = order.Id,
            Version = 1,
            IsEdit = envelope.IsEdit,
            RawPayload = rawPayload,
        };
        context.OrderVersions.Add(version);
        await context.SaveChangesAsync(cancellationToken);

        return order.Id;
    }

    /// <summary>
    /// The <c>UPDATE</c> locks the order's row, so two edits take turns numbering their versions (data model: OrderVersions).
    /// </summary>
    public async Task<long?> RestartForEditAsync(string platform, string platformOrderId, CancellationToken cancellationToken)
    {
        SqlParameter[] parameters =
        [
            VarChar("@platformOrderId", 64, platformOrderId),
            VarChar("@platform", 20, platform),
        ];

        int rows = await context.Database.ExecuteSqlRawAsync(RestartForEditSql, parameters, cancellationToken);
        if (rows == 0)
        {
            return null;
        }

        return await context.Orders
            .Where(order => order.PlatformOrderId == platformOrderId && order.Platform == platform)
            .Select(order => order.Id)
            .SingleAsync(cancellationToken);
    }

    public async Task AddEditVersionAsync(long orderId, string rawPayload, CancellationToken cancellationToken)
    {
        short? latest = await context.OrderVersions
            .Where(version => version.OrderId == orderId)
            .MaxAsync(version => (short?)version.Version, cancellationToken);

        short next = 1;
        if (latest is not null)
        {
            next = (short)(latest.Value + 1);
        }

        OrderVersion edit = new()
        {
            OrderId = orderId,
            Version = next,
            IsEdit = true,
            RawPayload = rawPayload,
        };
        context.OrderVersions.Add(edit);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DuplicateKeys.IsDuplicateOf(exception, PayloadKey))
        {
            throw new PayloadAlreadyStoredException(exception);
        }
    }

    /// <summary>
    /// Typed like the column, so SQL can seek the key instead of converting every row.
    /// </summary>
    private static SqlParameter VarChar(string name, int size, string value)
    {
        SqlParameter parameter = new(name, SqlDbType.VarChar, size);
        parameter.Value = value;
        return parameter;
    }
}
