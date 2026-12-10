using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace DAL;

internal static class WaitlistWhatsAppConsentConfiguration
{
    public static void Configure(ModelBuilder modelBuilder, bool sqlServer)
    {
        var utc = new ValueConverter<DateTimeOffset, DateTimeOffset>(v => v.ToUniversalTime(), v => v.ToUniversalTime());
        modelBuilder.Entity<WaitlistWhatsAppConsent>(consent =>
        {
            consent.ToTable("WaitlistWhatsAppConsents", table =>
            {
                table.HasCheckConstraint("CK_WaitlistWhatsAppConsents_State",
                    "([ChallengeDigest] IS NOT NULL AND [ExpiresAt] IS NOT NULL AND [VerifiedAt] IS NULL) OR ([ChallengeDigest] IS NULL AND [ExpiresAt] IS NULL AND [VerifiedAt] IS NOT NULL)");
                table.HasCheckConstraint("CK_WaitlistWhatsAppConsents_Digests",
                    sqlServer ? "LEN([SenderDigest]) = 64 AND ([ChallengeDigest] IS NULL OR LEN([ChallengeDigest]) = 64)"
                        : "length([SenderDigest]) = 64 AND ([ChallengeDigest] IS NULL OR length([ChallengeDigest]) = 64)");
                table.HasCheckConstraint("CK_WaitlistWhatsAppConsents_Revision",
                    "[MembershipRevision] <> '00000000-0000-0000-0000-000000000000'");
            });
            consent.HasKey(c => new { c.GymId, c.AccountId }).IsClustered(false);
            consent.Property(c => c.AccountId).HasMaxLength(450);
            consent.Property(c => c.SenderDigest).HasMaxLength(64).IsFixedLength().IsRequired();
            consent.Property(c => c.ChallengeDigest).HasMaxLength(64).IsFixedLength();
            consent.Property(c => c.ExpiresAt).HasConversion(utc);
            consent.Property(c => c.VerifiedAt).HasConversion(utc);
            consent.HasOne<GymMembership>().WithMany().HasForeignKey(c => new { c.AccountId, c.GymId }).OnDelete(DeleteBehavior.Restrict);
            consent.HasOne<Student>().WithMany().HasForeignKey(c => new { c.GymId, c.StudentId })
                .HasPrincipalKey(s => new { s.GymId, s.Id }).OnDelete(DeleteBehavior.Restrict);
            consent.HasIndex(c => c.ChallengeDigest).IsUnique().HasFilter("[ChallengeDigest] IS NOT NULL");
        });
    }
}
