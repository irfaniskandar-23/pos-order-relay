using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace OrderPlane.Functions.Data;

// The relay database (data-model.md). With its migrations, this model is the database's one definition
// (ADR-0026 §3). It's the unit of work: one per function execution, shared by its repositories (ADR-0026 §2).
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

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // EF Core would index every foreign key. Each index here is declared for a query it serves instead, as
        // the data model lists them, and it rules out two: Orders.PosCustomerId and Orders.PosStoreId.
        configurationBuilder.Conventions.Remove<ForeignKeyIndexConvention>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("dbo");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(RelayDbContext).Assembly);
    }
}
