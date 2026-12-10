using Entity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace DAL;

internal static class ClassWaitlistHoldConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        var utc = new ValueConverter<DateTimeOffset, DateTimeOffset>(value => value.ToUniversalTime(), value => value.ToUniversalTime());
        modelBuilder.Entity<ClassWaitlistHold>(hold =>
        {
            hold.ToTable("ClassWaitlistHolds", table =>
            {
                table.HasCheckConstraint("CK_ClassWaitlistHolds_Duration", "[ExpiresAt] > [IssuedAt]");
                table.HasCheckConstraint("CK_ClassWaitlistHolds_Closure",
                    "([ClosedAt] IS NULL AND [ClosureReason] IS NULL) OR ([ClosedAt] IS NOT NULL AND [ClosedAt] >= [IssuedAt] AND [ClosureReason] IS NOT NULL AND [ClosureReason] IN (1, 2, 3, 4))");
            });
            hold.HasKey(h => h.Id);
            hold.Property(h => h.Id).ValueGeneratedNever();
            hold.Property(h => h.IssuedAt).HasConversion(utc);
            hold.Property(h => h.ExpiresAt).HasConversion(utc);
            hold.Property(h => h.ClosedAt).HasConversion(utc);

            // The exact queue entry already restrictively binds the class and student to the gym.
            hold.HasOne<ClassWaitlistEntry>().WithMany()
                .HasForeignKey(h => new { h.GymId, h.ClassId, h.StudentId, h.EntryId })
                .HasPrincipalKey(e => new { e.GymId, e.ClassId, e.StudentId, e.Id })
                .OnDelete(DeleteBehavior.Restrict);
            hold.HasIndex(h => h.EntryId).IsUnique().HasFilter("[ClosedAt] IS NULL");
            hold.HasIndex(h => new { h.GymId, h.ClassId, h.StudentId }).IsUnique().HasFilter("[ClosedAt] IS NULL");
            hold.HasIndex(h => new { h.GymId, h.ExpiresAt, h.Id }).HasFilter("[ClosedAt] IS NULL");
        });
    }
}
