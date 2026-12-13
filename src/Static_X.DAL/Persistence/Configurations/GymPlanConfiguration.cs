using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

internal static class GymPlanConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GymPlan>(plan =>
        {
            plan.ToTable("GymPlans", table => table.HasCheckConstraint("CK_GymPlans_WeeklyBookingLimit", "[WeeklyBookingLimit] > 0"));
            plan.HasKey(row => row.Id);
            plan.Property(row => row.Name).HasMaxLength(100);
            plan.Property(row => row.Description).HasMaxLength(500);
            plan.HasOne<Gym>().WithMany().HasForeignKey(row => row.GymId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<StudentGymPlan>(assignment =>
        {
            assignment.ToTable("StudentGymPlans");
            assignment.HasKey(row => new { row.GymId, row.StudentId });
            assignment.HasOne<Student>().WithMany().HasForeignKey(row => new { row.GymId, row.StudentId })
                .HasPrincipalKey(row => new { row.GymId, row.Id }).OnDelete(DeleteBehavior.Restrict);
            assignment.HasOne(row => row.Plan).WithMany().HasForeignKey(row => new { row.GymId, row.PlanId })
                .HasPrincipalKey(row => new { row.GymId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
