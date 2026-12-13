using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

internal static class FeeReminderConsentConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        var consent = modelBuilder.Entity<FeeReminderConsent>();
        consent.ToTable("FeeReminderConsents");
        consent.HasKey(row => new { row.AccountId, row.GymId }).IsClustered(false);
        consent.Property(row => row.AccountId).HasMaxLength(450);
        consent.Property(row => row.SenderDigest).HasMaxLength(64).IsUnicode(false);
        consent.Property(row => row.ChallengeDigest).HasMaxLength(64).IsUnicode(false);
        consent.HasIndex(row => new { row.GymId, row.ChallengeDigest }).IsUnique().HasFilter("[ChallengeDigest] IS NOT NULL");
        consent.HasOne<GymMembership>().WithMany().HasForeignKey(row => new { row.AccountId, row.GymId }).OnDelete(DeleteBehavior.Restrict);
        consent.HasOne<Student>().WithMany().HasForeignKey(row => new { row.GymId, row.StudentId })
            .HasPrincipalKey(row => new { row.GymId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
