using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

internal static class FeeReminderSimulationConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        var simulation = modelBuilder.Entity<FeeReminderSimulation>();
        simulation.ToTable("FeeReminderSimulations");
        simulation.HasKey(row => row.Id);
        simulation.Property(row => row.Phase).HasMaxLength(8).IsRequired();
        simulation.Property(row => row.DeliveryStatus).HasMaxLength(24).IsRequired();
        simulation.HasIndex(row => new { row.GymId, row.BusinessDate, row.Phase, row.StudentId }).IsUnique();
        simulation.HasIndex(row => new { row.GymId, row.Id });
        simulation.HasOne<Student>().WithMany().HasForeignKey(row => new { row.GymId, row.StudentId })
            .HasPrincipalKey(row => new { row.GymId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var attempt = modelBuilder.Entity<FeeReminderAttempt>();
        attempt.ToTable("FeeReminderAttempts");
        attempt.HasKey(row => row.SimulationId);
        attempt.Property(row => row.VerificationBinding).HasMaxLength(64).IsUnicode(false).IsRequired();
        attempt.HasOne(row => row.Simulation).WithOne().HasForeignKey<FeeReminderAttempt>(row => row.SimulationId)
            .OnDelete(DeleteBehavior.Restrict);
        attempt.HasIndex(row => new { row.State, row.SimulationId });
    }
}
