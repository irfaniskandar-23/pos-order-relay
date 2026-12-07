using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using OrderPlane.Functions.Adapters.Sql.Tables;

namespace OrderPlane.Functions.Adapters.Sql;

/// <summary>
/// The relay database, built only by migrations (ADR-0026 §2–3). Each table is in <c>Tables/</c>, as in the data model.
/// </summary>
public sealed class RelayDbContext(DbContextOptions<RelayDbContext> options) : DbContext(options)
{
    public DbSet<PosCustomer> PosCustomers => Set<PosCustomer>();

    public DbSet<PosStore> PosStores => Set<PosStore>();

    public DbSet<PlatformStore> PlatformStores => Set<PlatformStore>();

    public DbSet<PosStoreBreaker> PosStoreBreakers => Set<PosStoreBreaker>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<OrderVersion> OrderVersions => Set<OrderVersion>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<ProcessingResult> ProcessingResults => Set<ProcessingResult>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("dbo");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(RelayDbContext).Assembly);
    }

    /// <summary>
    /// No hidden index per foreign key: every index is one the data model lists.
    /// <see href="https://learn.microsoft.com/ef/core/modeling/bulk-configuration#removing-an-existing-convention"/>
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Conventions.Remove(typeof(ForeignKeyIndexConvention));
    }
}
