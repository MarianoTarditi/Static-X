using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

internal static class ClassAttendanceConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ClassAttendance>(attendance =>
        {
            attendance.ToTable("ClassAttendances");
            attendance.HasKey(a => new { a.GymId, a.ClassId, a.StudentId });
            attendance.HasOne<GymClassSession>().WithMany().HasForeignKey(a => new { a.GymId, a.ClassId })
                .HasPrincipalKey(c => new { c.GymId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            attendance.HasOne<Student>().WithMany().HasForeignKey(a => new { a.GymId, a.StudentId })
                .HasPrincipalKey(s => new { s.GymId, s.Id }).OnDelete(DeleteBehavior.Restrict);
            attendance.HasOne<GymMembership>().WithMany().HasForeignKey(a => new { AccountId = a.MarkedBy, a.GymId })
                .OnDelete(DeleteBehavior.Restrict);
            attendance.Property(a => a.MarkedBy).HasMaxLength(450);
        });
    }
}
