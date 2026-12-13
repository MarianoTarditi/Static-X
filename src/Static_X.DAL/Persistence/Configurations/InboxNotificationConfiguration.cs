using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

internal static class InboxNotificationConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<InboxNotification>(notification =>
        {
            notification.ToTable("InboxNotifications", table => table.HasCheckConstraint("CK_InboxNotifications_Source",
                "([ClassId] IS NULL AND [ClassCancelledAt] IS NULL AND [ReleasedBookings] IS NULL AND " +
                "(([BusinessDate] IS NOT NULL AND [StudentId] IS NULL AND [PaymentId] IS NULL) OR ([BusinessDate] IS NULL AND [StudentId] IS NOT NULL AND [PaymentId] IS NOT NULL))) OR " +
                "([ClassId] IS NOT NULL AND [ClassCancelledAt] IS NOT NULL AND [ReleasedBookings] IS NOT NULL AND [ReleasedBookings] >= 0 AND [BusinessDate] IS NULL AND [StudentId] IS NULL AND [PaymentId] IS NULL)"));
            notification.HasKey(row => row.Id);
            notification.Property(row => row.AccountId).HasMaxLength(450);
            notification.HasIndex(row => new { row.GymId, row.AccountId, row.BusinessDate }).IsUnique().HasFilter("[BusinessDate] IS NOT NULL");
            notification.HasIndex(row => new { row.GymId, row.AccountId, row.PaymentId }).IsUnique().HasFilter("[PaymentId] IS NOT NULL");
            notification.HasIndex(row => new { row.GymId, row.AccountId, row.ClassId }).IsUnique().HasFilter("[ClassId] IS NOT NULL");
            notification.HasIndex(row => new { row.GymId, row.AccountId, row.Id });
            notification.HasIndex(row => new { row.GymId, row.AccountId, row.Id }, "IX_InboxNotifications_Unread").HasFilter("[ReadAt] IS NULL");
            notification.HasOne(row => row.CashClosing).WithMany().HasForeignKey(row => new { row.GymId, row.BusinessDate }).OnDelete(DeleteBehavior.Restrict);
            notification.HasOne(row => row.Payment).WithMany().HasForeignKey(row => new { row.GymId, row.StudentId, row.PaymentId })
                .HasPrincipalKey(row => new { row.GymId, row.StudentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
            notification.HasOne(row => row.ClassSession).WithMany().HasForeignKey(row => new { row.GymId, row.ClassId })
                .HasPrincipalKey(row => new { row.GymId, row.Id }).OnDelete(DeleteBehavior.Restrict);
            notification.HasOne<GymMembership>().WithMany().HasForeignKey(row => new { row.AccountId, row.GymId }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<NotificationPreference>(preference =>
        {
            preference.ToTable("NotificationPreferences");
            preference.HasKey(row => new { row.AccountId, row.GymId }).IsClustered(false);
            preference.Property(row => row.AccountId).HasMaxLength(450);
            preference.Property(row => row.ClassCancelled).HasDefaultValue(true);
            preference.HasOne<GymMembership>().WithOne().HasForeignKey<NotificationPreference>(row => new { row.AccountId, row.GymId })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
