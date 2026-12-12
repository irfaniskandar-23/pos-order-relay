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

    public DbSet<StoreWaitingForSetup> StoresWaitingForSetup => Set<StoreWaitingForSetup>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        EntityTypeBuilder<SystemStatus> systemStatus = modelBuilder.Entity<SystemStatus>();
        systemStatus.HasNoKey();
        systemStatus.ToView("SystemStatus", OpsSchema);

        EntityTypeBuilder<MerchantStore> stores = modelBuilder.Entity<MerchantStore>();
        stores.HasNoKey();
        stores.ToView("Stores", OpsSchema);

        EntityTypeBuilder<StoreWaitingForSetup> storesWaitingForSetup = modelBuilder.Entity<StoreWaitingForSetup>();
        storesWaitingForSetup.HasNoKey();
        storesWaitingForSetup.ToView("StoresWaitingForSetup", OpsSchema);
    }
}
