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
                    "([State] IN (2, 3, 4) AND [CompletedAt] IS NOT NULL AND [CompletedAt] >= [CreatedAt] AND [LeaseId] IS NULL AND [LeaseExpiresAt] IS NULL) OR [State] IN (5, 6, 7, 8)");
                table.HasCheckConstraint("CK_ClassWaitlistNotices_Dispatch",
                    "([State] IN (0, 1, 2, 3, 4) AND [DispatchStartedAt] IS NULL AND [ProviderMessageId] IS NULL) OR " +
                    "([State] IN (5, 6, 7, 8) AND [Attempts] = 1 AND [LeaseId] IS NOT NULL AND [LeaseExpiresAt] IS NULL AND [DispatchStartedAt] IS NOT NULL AND [DispatchStartedAt] >= [CreatedAt] AND " +
                    "(([State] = 5 AND [CompletedAt] IS NULL) OR ([State] IN (6, 7, 8) AND [CompletedAt] IS NOT NULL AND [CompletedAt] >= [DispatchStartedAt])) AND " +
                    "(([State] = 6 AND [ProviderMessageId] IS NOT NULL AND [ProviderMessageId] <> '') OR ([State] IN (5, 7, 8) AND [ProviderMessageId] IS NULL)))");
                table.HasCheckConstraint("CK_ClassWaitlistNotices_Time", "[NextAttemptAt] >= [CreatedAt]");
                table.HasCheckConstraint("CK_ClassWaitlistNotices_Status", "([DispatchWabaId] IS NULL AND [DispatchPhoneNumberId] IS NULL AND [StatusMessageId] IS NULL AND [DeliveryEvidence] = 0 AND [StatusConflict] = 0) OR ([DispatchWabaId] IS NOT NULL AND [DispatchWabaId] <> '' AND [DispatchPhoneNumberId] IS NOT NULL AND [DispatchPhoneNumberId] <> '' AND [DispatchStartedAt] IS NOT NULL AND [LeaseId] IS NOT NULL AND [DeliveryEvidence] BETWEEN 0 AND 15 AND (([StatusMessageId] IS NULL AND [DeliveryEvidence] = 0) OR ([StatusMessageId] IS NOT NULL AND [StatusMessageId] <> '' AND [DeliveryEvidence] > 0)))");
            });
            notice.HasKey(n => new { n.GymId, n.OfferId });
            notice.Property(n => n.OfferId).ValueGeneratedNever();
            notice.Property(n => n.CreatedAt).HasConversion(utc);
            notice.Property(n => n.NextAttemptAt).HasConversion(utc);
            notice.Property(n => n.LeaseExpiresAt).HasConversion(utc);
            notice.Property(n => n.CompletedAt).HasConversion(utc);
            notice.Property(n => n.DispatchStartedAt).HasConversion(utc);
            notice.Property(n => n.ProviderMessageId).HasMaxLength(512);
            notice.Property(n => n.DispatchWabaId).HasMaxLength(32);
            notice.Property(n => n.DispatchPhoneNumberId).HasMaxLength(32);
            notice.Property(n => n.StatusMessageId).HasMaxLength(512);
            notice.Property(n => n.DeliveryEvidence).HasDefaultValue(ClassWaitlistDispatchEvidence.None);
            notice.Property(n => n.StatusConflict).HasDefaultValue(false);
            notice.HasIndex(n => n.LeaseId).IsUnique().HasFilter("[DispatchWabaId] IS NOT NULL");
            notice.HasIndex(n => new { n.DispatchWabaId, n.DispatchPhoneNumberId, n.StatusMessageId }).IsUnique()
                .HasFilter("[StatusMessageId] IS NOT NULL");
            notice.HasOne<ClassWaitlistHold>().WithMany().HasForeignKey(n => new { n.GymId, n.OfferId })
                .HasPrincipalKey(h => new { h.GymId, h.Id }).OnDelete(DeleteBehavior.Restrict);
            notice.HasIndex(n => new { n.GymId, n.State, n.NextAttemptAt, n.OfferId });
        });
    }
}
