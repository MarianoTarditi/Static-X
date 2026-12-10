using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

internal static class ReceptionConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Gym>().ToTable("Gimnasios", table =>
        {
            table.HasCheckConstraint("CK_Gimnasios_ReceptionGraceDays", "[ReceptionGraceDays] BETWEEN 0 AND 3");
            table.HasCheckConstraint("CK_Gimnasios_ReceptionWarningDays", "[ReceptionWarningDays] BETWEEN 0 AND 3");
            table.HasCheckConstraint("CK_Gimnasios_ReceptionDayPassPrice", "[ReceptionDayPassPriceCents] BETWEEN 0 AND 10000000000");
        });
        modelBuilder.Entity<ReceptionDayPass>(pass =>
        {
            pass.ToTable("ReceptionDayPasses", table =>
            {
                table.HasCheckConstraint("CK_ReceptionDayPasses_Amount", "[AmountCents] BETWEEN 1 AND 10000000000");
                table.HasCheckConstraint("CK_ReceptionDayPasses_Method", "[Method] IN (1, 2, 3)");
            });
            pass.HasIndex(row => new { row.GymId, row.BusinessDate, row.StudentId }).IsUnique();
            pass.HasIndex(row => new { row.GymId, row.RequestId }).IsUnique();
            pass.HasIndex(row => new { row.GymId, row.CreatedAt });
            pass.Property(row => row.ActorId).HasMaxLength(450);
            pass.HasOne<Student>().WithMany().HasForeignKey(row => new { row.GymId, row.StudentId })
                .HasPrincipalKey(row => new { row.GymId, row.Id }).OnDelete(DeleteBehavior.Restrict);
            pass.HasOne<GymMembership>().WithMany().HasForeignKey(row => new { AccountId = row.ActorId, row.GymId })
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Gym>().Property(gym => gym.ReceptionGraceDays).HasDefaultValue(0);
        modelBuilder.Entity<Gym>().Property(gym => gym.ReceptionWarningDays).HasDefaultValue(0);
        modelBuilder.Entity<ReceptionVisit>(visit =>
        {
            visit.ToTable("ReceptionVisits", table => table.HasCheckConstraint("CK_ReceptionVisits_ExitAudit",
                "([ExitedAt] IS NULL AND [ExitedBy] IS NULL) OR ([ExitedAt] IS NOT NULL AND [ExitedBy] IS NOT NULL)"));
            visit.HasKey(row => row.OpeningAttemptId);
            visit.Property(row => row.OpeningAttemptId).ValueGeneratedNever();
            visit.Property(row => row.ExitedBy).HasMaxLength(450);
            visit.HasIndex(row => new { row.GymId, row.StudentId }).IsUnique().HasFilter("[ExitedAt] IS NULL");
            visit.HasOne(row => row.OpeningAttempt).WithMany().HasForeignKey(row => new { row.GymId, row.StudentId, row.OpeningAttemptId })
                .HasPrincipalKey(attempt => new { attempt.GymId, attempt.StudentId, attempt.Id }).OnDelete(DeleteBehavior.Restrict);
            visit.HasOne<GymMembership>().WithMany().HasForeignKey(row => new { AccountId = row.ExitedBy, row.GymId })
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ReceptionDevice>(device =>
        {
            device.ToTable("ReceptionDevices");
            device.HasKey(row => row.Id);
            device.Property(row => row.Id).ValueGeneratedNever();
            device.Property(row => row.Name).HasMaxLength(80);
            device.Property(row => row.CredentialHash).HasMaxLength(32).IsFixedLength();
            device.HasOne<Gym>().WithMany().HasForeignKey(row => row.GymId).OnDelete(DeleteBehavior.Restrict);
            device.HasIndex(row => new { row.GymId, row.Id });
        });
        modelBuilder.Entity<ReceptionOfflineRecord>(record =>
        {
            record.ToTable("ReceptionOfflineRecords", table =>
            {
                table.HasCheckConstraint("CK_ReceptionOfflineRecords_Kind", "[Kind] IN ('Entry', 'Exit')");
                table.HasCheckConstraint("CK_ReceptionOfflineRecords_Review",
                    "([Disposition] IS NULL AND [ReviewedAt] IS NULL AND [ReviewedBy] IS NULL) OR " +
                    "([Disposition] IS NOT NULL AND [Disposition] IN ('Acknowledged', 'Discarded') AND [ReviewedAt] IS NOT NULL AND [ReviewedBy] IS NOT NULL)");
            });
            record.Property(row => row.Kind).HasMaxLength(5);
            record.Property(row => row.Disposition).HasMaxLength(12);
            record.Property(row => row.ReceivedBy).HasMaxLength(450);
            record.Property(row => row.ReviewedBy).HasMaxLength(450);
            record.HasIndex(row => new { row.GymId, row.DeviceId, row.EventId }).IsUnique();
            record.HasIndex(row => new { row.GymId, row.Id }).HasFilter("[Disposition] IS NULL");
            record.HasOne<ReceptionDevice>().WithMany().HasForeignKey(row => new { row.GymId, row.DeviceId })
                .HasPrincipalKey(row => new { row.GymId, row.Id }).OnDelete(DeleteBehavior.Restrict);
            record.HasOne<Student>().WithMany().HasForeignKey(row => new { row.GymId, row.StudentId })
                .HasPrincipalKey(row => new { row.GymId, row.Id }).OnDelete(DeleteBehavior.Restrict);
            record.HasOne<GymMembership>().WithMany().HasForeignKey(row => new { AccountId = row.ReceivedBy, row.GymId })
                .OnDelete(DeleteBehavior.Restrict);
            record.HasOne<GymMembership>().WithMany().HasForeignKey(row => new { AccountId = row.ReviewedBy, row.GymId })
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ReceptionPaymentLink>(link =>
        {
            link.ToTable("ReceptionPaymentLinks");
            link.HasKey(row => row.AttemptId);
            link.Property(row => row.AttemptId).ValueGeneratedNever();
            link.HasIndex(row => row.PaymentId).IsUnique();
            link.Property(row => row.LinkedBy).HasMaxLength(450);
            link.HasOne(row => row.Attempt).WithMany().HasForeignKey(row => new { row.GymId, row.StudentId, row.AttemptId })
                .HasPrincipalKey(attempt => new { attempt.GymId, attempt.StudentId, attempt.Id }).OnDelete(DeleteBehavior.Restrict);
            link.HasOne(row => row.Payment).WithMany().HasForeignKey(row => new { row.GymId, row.StudentId, row.PaymentId })
                .HasPrincipalKey(payment => new { payment.GymId, payment.StudentId, payment.Id }).OnDelete(DeleteBehavior.Restrict);
            link.HasOne<GymMembership>().WithMany().HasForeignKey(row => new { AccountId = row.LinkedBy, row.GymId })
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ReceptionAttempt>(attempt =>
        {
            attempt.Property(a => a.ActorId).HasMaxLength(450).IsRequired();
            attempt.Property(a => a.Reason).HasConversion<string>().HasMaxLength(24).IsRequired();
            attempt.HasIndex(a => a.PassId).IsUnique().HasFilter("[PassId] IS NOT NULL");
            attempt.HasOne<Student>().WithMany().HasForeignKey(a => new { a.GymId, a.StudentId })
                .HasPrincipalKey(s => new { s.GymId, s.Id }).OnDelete(DeleteBehavior.Restrict);
            attempt.ToTable("ReceptionAttempts", table => table.HasCheckConstraint("CK_ReceptionAttempts_Reason",
                "[Reason] IN ('InactiveStudent', 'NoPayment', 'CoverageNotStarted', 'CoverageExpired', 'PaidCoverage', 'GracePeriod', 'CoverageExpiringSoon', 'AuthorizedException', 'DayPass')"));
        });
    }
}
