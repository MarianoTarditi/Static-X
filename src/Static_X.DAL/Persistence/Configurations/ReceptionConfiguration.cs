using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

internal static class ReceptionConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Gym>().ToTable("Gimnasios", table =>
        {
            table.HasCheckConstraint("CK_Gimnasios_ReceptionWarningDays", "[ReceptionWarningDays] BETWEEN 0 AND 3");
        });
        modelBuilder.Entity<Gym>().Property(gym => gym.ReceptionWarningDays).HasDefaultValue(0);
        modelBuilder.Entity<ReceptionAttempt>(attempt =>
        {
            attempt.Property(a => a.ActorId).HasMaxLength(450).IsRequired();
            attempt.Property(a => a.Reason).HasConversion<string>().HasMaxLength(24).IsRequired();
            attempt.HasOne<Student>().WithMany().HasForeignKey(a => new { a.GymId, a.StudentId })
                .HasPrincipalKey(s => new { s.GymId, s.Id }).OnDelete(DeleteBehavior.Restrict);
            attempt.ToTable("ReceptionAttempts", table => table.HasCheckConstraint("CK_ReceptionAttempts_Reason",
                "[Reason] IN ('InactiveStudent', 'NoPayment', 'CoverageNotStarted', 'CoverageExpired', 'PaidCoverage', 'CoverageExpiringSoon')"));
        });
    }
}
