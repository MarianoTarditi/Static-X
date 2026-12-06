using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

internal static class ClassBookingConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ClassBooking>(booking =>
        {
            booking.ToTable("ClassBookings");
            booking.HasKey(b => b.Id);
            booking.Property(b => b.Id).ValueGeneratedNever();
            booking.HasOne<GymClassSession>().WithMany().HasForeignKey(b => new { b.GymId, b.ClassId })
                .HasPrincipalKey(s => new { s.GymId, s.Id }).OnDelete(DeleteBehavior.Restrict);
            booking.HasOne<Student>().WithMany().HasForeignKey(b => new { b.GymId, b.StudentId })
                .HasPrincipalKey(s => new { s.GymId, s.Id }).OnDelete(DeleteBehavior.Restrict);
            booking.HasIndex(b => new { b.GymId, b.ClassId, b.StudentId }).IsUnique().HasFilter("[ReleasedAt] IS NULL");
        });
    }
}
