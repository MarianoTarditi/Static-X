using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

internal static class ReceptionConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ReceptionAttempt>(attempt =>
        {
            attempt.Property(a => a.ActorId).HasMaxLength(450).IsRequired();
            attempt.Property(a => a.Reason).HasConversion<string>().HasMaxLength(24).IsRequired();
            attempt.HasIndex(a => a.PassId).IsUnique().HasFilter("[PassId] IS NOT NULL");
            attempt.HasOne<Student>().WithMany().HasForeignKey(a => new { a.GymId, a.StudentId })
                .HasPrincipalKey(s => new { s.GymId, s.Id }).OnDelete(DeleteBehavior.Restrict);
            attempt.ToTable("ReceptionAttempts", table => table.HasCheckConstraint("CK_ReceptionAttempts_Reason",
                "[Reason] IN ('InactiveStudent', 'NoPayment', 'CoverageNotStarted', 'CoverageExpired', 'PaidCoverage')"));
        });
    }
}
