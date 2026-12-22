using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

/// <summary>Maps the two append-only audit tables: fee collection events and session events.</summary>
internal static class AuditConfiguration
{
    /// <summary>Configures both tables without foreign keys so each record outlives the row, session or person it describes.</summary>
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PaymentAuditEntry>(entry =>
        {
            entry.ToTable("PaymentAuditEntries", table =>
            {
                table.HasCheckConstraint("CK_PaymentAuditEntries_Gym", "[GymId] > 0");
                table.HasCheckConstraint("CK_PaymentAuditEntries_Event", "[Event] BETWEEN 1 AND 4");
            });
            entry.HasKey(row => row.Id);
            entry.Property(row => row.ActorId).HasMaxLength(450).IsRequired();
            entry.Property(row => row.ActorName).HasMaxLength(256).IsRequired();
            entry.Property(row => row.StudentName).HasMaxLength(256);
            entry.Property(row => row.Detail).HasMaxLength(500);
            entry.Property(row => row.IpAddress).HasMaxLength(45);
            entry.Property(row => row.UserAgent).HasMaxLength(512);
            entry.Property(row => row.DeviceLabel).HasMaxLength(80);
            entry.HasIndex(row => new { row.GymId, row.OccurredAtUtc });
            entry.HasIndex(row => new { row.GymId, row.StudentId, row.Id });
        });
        modelBuilder.Entity<SessionAuditEntry>(entry =>
        {
            entry.ToTable("SessionAuditEntries", table =>
                table.HasCheckConstraint("CK_SessionAuditEntries_Event", "[Event] BETWEEN 1 AND 9"));
            entry.HasKey(row => row.Id);
            entry.Property(row => row.AccountId).HasMaxLength(450);
            entry.Property(row => row.Email).HasMaxLength(256).IsRequired();
            entry.Property(row => row.AdministratorId).HasMaxLength(450);
            entry.Property(row => row.AdministratorEmail).HasMaxLength(256);
            entry.Property(row => row.IpAddress).HasMaxLength(45);
            entry.Property(row => row.UserAgent).HasMaxLength(512);
            entry.Property(row => row.DeviceLabel).HasMaxLength(80);
            entry.HasIndex(row => row.OccurredAtUtc);
            entry.HasIndex(row => new { row.AccountId, row.OccurredAtUtc });
            entry.HasIndex(row => row.SessionId);
        });
    }
}
