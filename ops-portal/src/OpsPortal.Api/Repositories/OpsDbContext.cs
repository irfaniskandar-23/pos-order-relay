using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OpsPortal.Api.Repositories;

/// <summary>The ops database, which the portal owns: only the re-run audit log (ADR-0014 §6).</summary>
public sealed class OpsDbContext(DbContextOptions<OpsDbContext> options) : DbContext(options)
{
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AuditEntry>(ConfigureAuditEntry);
    }

    /// <summary>Exactly the data model's table, constraints and index included.</summary>
    private static void ConfigureAuditEntry(EntityTypeBuilder<AuditEntry> entry)
    {
        entry.ToTable("AuditEntries", "dbo", AddChecks);
        entry.HasKey(row => row.Id).HasName("PK_AuditEntries");
        entry.Property(row => row.Id).UseIdentityColumn();
        entry.Property(row => row.UserId).HasMaxLength(100).IsUnicode(false);
        entry.Property(row => row.UserRole).HasMaxLength(20).IsUnicode(false);
        entry.Property(row => row.ActionType).HasMaxLength(20).IsUnicode(false);
        entry.Property(row => row.Platform).HasMaxLength(20).IsUnicode(false);
        entry.Property(row => row.PlatformOrderId).HasMaxLength(64).IsUnicode(false);
        entry.Property(row => row.Outcome).HasMaxLength(20).IsUnicode(false);
        entry.Property(row => row.OutcomeReason).HasMaxLength(500);
        entry.Property(row => row.CreatedAt)
            .HasPrecision(3)
            .HasDefaultValueSql("TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')", "DF_AuditEntries_CreatedAt");
        entry.HasIndex(row => new { row.PlatformOrderId, row.Platform }).HasDatabaseName("IX_AuditEntries_PlatformOrderId_Platform");
    }

    private static void AddChecks(TableBuilder<AuditEntry> table)
    {
        table.HasCheckConstraint("CK_AuditEntries_UserRole", "UserRole IN ('ADMIN','SUPPORT')");
        table.HasCheckConstraint("CK_AuditEntries_ActionType", "ActionType IN ('RERUN')");
        table.HasCheckConstraint(
            "CK_AuditEntries_Outcome",
            "(Outcome = 'QUEUED' AND RerunNumber IS NOT NULL) OR (Outcome IN ('SKIPPED','FAILED') AND RerunNumber IS NULL AND OutcomeReason IS NOT NULL)");
        table.HasCheckConstraint("CK_AuditEntries_RerunNumber", "RerunNumber >= 1");
        table.HasCheckConstraint("CK_AuditEntries_CreatedAt_Utc", "DATEPART(TZOFFSET, CreatedAt) = 0");
    }
}
