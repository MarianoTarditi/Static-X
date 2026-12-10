using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

internal static class ClassWaitlistEntryConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ClassWaitlistEntry>(entry =>
        {
            entry.ToTable("ClassWaitlistEntries", table =>
            {
                table.HasCheckConstraint("CK_ClassWaitlistEntries_Sequence", "[Sequence] > 0");
                table.HasCheckConstraint("CK_ClassWaitlistEntries_Closure",
                    "([ClosedAt] IS NULL AND [ClosureReason] IS NULL) OR ([ClosedAt] IS NOT NULL AND [ClosureReason] IS NOT NULL AND [ClosureReason] IN (1, 2, 3, 4, 5, 6))");
            });
            entry.HasKey(e => e.Id);
            entry.Property(e => e.Id).ValueGeneratedNever();
            entry.HasOne<GymClassSession>().WithMany().HasForeignKey(e => new { e.GymId, e.ClassId })
                .HasPrincipalKey(s => new { s.GymId, s.Id }).OnDelete(DeleteBehavior.Restrict);
            entry.HasOne<Student>().WithMany().HasForeignKey(e => new { e.GymId, e.StudentId })
                .HasPrincipalKey(s => new { s.GymId, s.Id }).OnDelete(DeleteBehavior.Restrict);
            entry.HasIndex(e => new { e.GymId, e.ClassId, e.StudentId }).IsUnique().HasFilter("[ClosedAt] IS NULL");
            entry.HasIndex(e => new { e.GymId, e.ClassId, e.Sequence }).IsUnique();
            entry.HasIndex(e => new { e.GymId, e.ClassId, e.ClosedAt, e.Sequence });
        });
    }
}
