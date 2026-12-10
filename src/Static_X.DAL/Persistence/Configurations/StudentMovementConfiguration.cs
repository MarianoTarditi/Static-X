using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

internal static class StudentMovementConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Student>().Property(student => student.IsActive).IsConcurrencyToken();
        modelBuilder.Entity<StudentMovement>(movement =>
        {
            movement.ToTable("StudentMovements", table => table.HasCheckConstraint("CK_StudentMovements_Kind", "[Kind] IN (1, 2, 3)"));
            movement.HasIndex(row => new { row.GymId, row.BusinessDate });
            movement.HasOne(row => row.Student).WithMany().HasForeignKey(row => new { row.GymId, row.StudentId })
                .HasPrincipalKey(student => new { student.GymId, student.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<StudentMovementCoverage>(coverage =>
        {
            coverage.ToTable("StudentMovementCoverage", table => table.HasCheckConstraint("CK_StudentMovementCoverage_Id", "[Id] = 1"));
            coverage.Property(row => row.Id).ValueGeneratedNever();
        });
    }
}
