using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OpsPortal.Api.Repositories;

/// <summary>
/// The relay database's <c>ops</c> objects, read-only. The order plane's migrations build them (ADR-0027 §2).
/// </summary>
public sealed class RelayDbContext(DbContextOptions<RelayDbContext> options) : DbContext(options)
{
    private const string OpsSchema = "ops";

    public DbSet<SystemStatus> SystemStatus => Set<SystemStatus>();

    public DbSet<MerchantStore> Stores => Set<MerchantStore>();

    public DbSet<OrderTimelineEvent> OrderTimeline => Set<OrderTimelineEvent>();

    public DbSet<OrderPayload> OrderPayloads => Set<OrderPayload>();

    /// <summary>The <c>ops.OrderList</c> function; its margins decide which orders are Stuck.</summary>
    /// <see href="https://learn.microsoft.com/ef/core/querying/user-defined-function-mapping#mapping-a-queryable-function-to-a-table-valued-function"/>
    public IQueryable<OrderListRow> OrderList(DateTimeOffset now, int queuedStuckSeconds, int retryStuckSeconds)
    {
        return FromExpression(() => OrderList(now, queuedStuckSeconds, retryStuckSeconds));
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        EntityTypeBuilder<SystemStatus> systemStatus = modelBuilder.Entity<SystemStatus>();
        systemStatus.HasNoKey();
        systemStatus.ToView("SystemStatus", OpsSchema);

        EntityTypeBuilder<MerchantStore> stores = modelBuilder.Entity<MerchantStore>();
        stores.HasNoKey();
        stores.ToView("Stores", OpsSchema);

        EntityTypeBuilder<OrderTimelineEvent> timeline = modelBuilder.Entity<OrderTimelineEvent>();
        timeline.HasNoKey();
        timeline.ToView("OrderTimeline", OpsSchema);

        EntityTypeBuilder<OrderPayload> payloads = modelBuilder.Entity<OrderPayload>();
        payloads.HasNoKey();
        payloads.ToView("OrderPayloads", OpsSchema);

        EntityTypeBuilder<OrderListRow> orderRows = modelBuilder.Entity<OrderListRow>();
        orderRows.HasNoKey();
        orderRows.Property(row => row.PlatformOrderId).HasMaxLength(64).IsUnicode(false);
        orderRows.Property(row => row.PlatformShortOrderNumber).HasMaxLength(32).IsUnicode(false);
        DbFunctionBuilder orderList = modelBuilder.HasDbFunction(() => OrderList(default, default, default));
        orderList.HasSchema(OpsSchema);
    }
}
