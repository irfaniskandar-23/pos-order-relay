using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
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
    /// The <c>UPDATE</c> locks the order's row, so two edits take turns numbering their versions (ADR-0026 §2).
    /// <see href="https://learn.microsoft.com/ef/core/saving/execute-insert-update-delete#executeupdate"/>
    /// </summary>
    public async Task<long?> RestartForEditAsync(string platform, string platformOrderId, CancellationToken cancellationToken)
    {
        IQueryable<Order> theOrder = context.Orders
            .Where(order => order.PlatformOrderId == platformOrderId && order.Platform == platform);

        int rows = await theOrder.ExecuteUpdateAsync(RestartAsReceived, cancellationToken);
        if (rows == 0)
        {
            return null;
        }

        return await theOrder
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
    /// Guarded by the expected status, because the processor may already have moved the order (ADR-0026 §1).
    /// </summary>
    public async Task MarkQueuedAsync(long orderId, CancellationToken cancellationToken)
    {
        await context.Orders
            .Where(order => order.Id == orderId && order.Status == OrderStatus.Received)
            .ExecuteUpdateAsync(MoveToQueued, cancellationToken);
    }

    private static void MoveToQueued(UpdateSettersBuilder<Order> setters)
    {
        setters.SetProperty(order => order.Status, OrderStatus.Queued);
        setters.SetProperty(order => order.StatusChangedAt, DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// The time moves only with the status, from the database's clock (data model: Orders). The condition becomes SQL's <c>CASE</c>.
    /// <see href="https://learn.microsoft.com/ef/core/providers/sql-server/functions#date-and-time-functions"/>
    /// </summary>
    private static void RestartAsReceived(UpdateSettersBuilder<Order> setters)
    {
        setters.SetProperty(order => order.StatusChangedAt, order => order.Status != OrderStatus.Received ? DateTimeOffset.UtcNow : order.StatusChangedAt);
        setters.SetProperty(order => order.Status, OrderStatus.Received);
        setters.SetProperty(order => order.ReasonCode, (string?)null);
        setters.SetProperty(order => order.NextTryAt, (DateTimeOffset?)null);
        setters.SetProperty(order => order.AttemptCount, (short)0);
    }
}
