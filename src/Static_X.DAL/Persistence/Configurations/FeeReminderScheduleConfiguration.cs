using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

internal static class FeeReminderScheduleConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        var schedule = modelBuilder.Entity<FeeReminderSchedule>();
        schedule.ToTable("FeeReminderSchedules");
        schedule.HasKey(row => row.GymId);
        schedule.Property(row => row.GymId).ValueGeneratedNever();
        schedule.HasOne<Gym>().WithOne().HasForeignKey<FeeReminderSchedule>(row => row.GymId).OnDelete(DeleteBehavior.Restrict);
    }
}
