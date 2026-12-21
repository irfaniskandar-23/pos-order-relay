using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OpsPortal.Api.Repositories;

/// <summary>The portal's database for audit entries and Assistant history (ADR-0014 §6).</summary>
public sealed class OpsDbContext(DbContextOptions<OpsDbContext> options) : DbContext(options)
{
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<AssistantConversation> AssistantConversations => Set<AssistantConversation>();

    public DbSet<AssistantTurn> AssistantTurns => Set<AssistantTurn>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AuditEntry>(ConfigureAuditEntry);
        modelBuilder.Entity<AssistantConversation>(ConfigureConversation);
        modelBuilder.Entity<AssistantTurn>(ConfigureTurn);
    }

    private static void ConfigureConversation(EntityTypeBuilder<AssistantConversation> conversation)
    {
        conversation.ToTable("AssistantConversations", "dbo");
        conversation.HasKey(row => row.Id);
        conversation.Property(row => row.Id).ValueGeneratedNever();
        conversation.Property(row => row.OwnerUserId).HasMaxLength(100).IsUnicode(false).UseCollation("Latin1_General_100_BIN2");
        conversation.Property(row => row.Title).HasMaxLength(200);
        conversation.Property(row => row.UpdatedAt).HasPrecision(3);
        conversation.HasIndex(row => new { row.OwnerUserId, row.UpdatedAt, row.Id }).IsDescending(false, true, true);
    }

    private static void ConfigureTurn(EntityTypeBuilder<AssistantTurn> turn)
    {
        turn.ToTable("AssistantTurns", "dbo");
        turn.HasKey(row => row.Id);
        turn.Property(row => row.Id).ValueGeneratedNever();
        turn.HasOne<AssistantConversation>().WithMany().HasForeignKey(row => row.ConversationId);
        turn.HasIndex(row => new { row.ConversationId, row.Number }).IsUnique();
        turn.Property(row => row.Question).HasMaxLength(2000);
        turn.Property(row => row.Answer).HasMaxLength(4000);
        turn.Property(row => row.UsageNote).HasMaxLength(500);
        turn.Property(row => row.CreatedAt).HasPrecision(3);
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
