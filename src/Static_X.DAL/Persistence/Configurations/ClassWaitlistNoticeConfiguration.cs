using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace DAL;

internal static class ClassWaitlistNoticeConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        var utc = new ValueConverter<DateTimeOffset, DateTimeOffset>(value => value.ToUniversalTime(), value => value.ToUniversalTime());
        modelBuilder.Entity<ClassWaitlistNotice>(notice =>
        {
            notice.ToTable("ClassWaitlistNotices", table =>
            {
                table.HasCheckConstraint("CK_ClassWaitlistNotices_Attempts", "[Attempts] >= 0 AND [Attempts] <= 3");
                table.HasCheckConstraint("CK_ClassWaitlistNotices_State",
                    "([State] = 0 AND [CompletedAt] IS NULL AND [LeaseId] IS NULL AND [LeaseExpiresAt] IS NULL) OR " +
                    "([State] = 1 AND [Attempts] > 0 AND [CompletedAt] IS NULL AND [LeaseId] IS NOT NULL AND [LeaseExpiresAt] IS NOT NULL AND [LeaseExpiresAt] > [CreatedAt]) OR " +
                    "([State] IN (2, 3, 4) AND [CompletedAt] IS NOT NULL AND [CompletedAt] >= [CreatedAt] AND [LeaseId] IS NULL AND [LeaseExpiresAt] IS NULL)");
                table.HasCheckConstraint("CK_ClassWaitlistNotices_Time", "[NextAttemptAt] >= [CreatedAt]");
            });
            notice.HasKey(n => new { n.GymId, n.OfferId });
            notice.Property(n => n.OfferId).ValueGeneratedNever();
            notice.Property(n => n.CreatedAt).HasConversion(utc);
            notice.Property(n => n.NextAttemptAt).HasConversion(utc);
            notice.Property(n => n.LeaseExpiresAt).HasConversion(utc);
            notice.Property(n => n.CompletedAt).HasConversion(utc);
            notice.HasOne<ClassWaitlistHold>().WithMany().HasForeignKey(n => new { n.GymId, n.OfferId })
                .HasPrincipalKey(h => new { h.GymId, h.Id }).OnDelete(DeleteBehavior.Restrict);
            notice.HasIndex(n => new { n.GymId, n.State, n.NextAttemptAt, n.OfferId });
        });
    }
}
