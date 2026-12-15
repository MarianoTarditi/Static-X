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
        attempt.Property(row => row.SenderWabaId).HasMaxLength(32).IsUnicode(false);
        attempt.Property(row => row.SenderPhoneNumberId).HasMaxLength(32).IsUnicode(false);
        attempt.Property(row => row.ProviderMessageId).HasMaxLength(512).IsUnicode(false);
        attempt.Property(row => row.StatusMessageId).HasMaxLength(512).IsUnicode(false);
        attempt.HasIndex(row => row.DeliveryReference).IsUnique();
        attempt.HasIndex(row => new { row.SenderWabaId, row.SenderPhoneNumberId, row.StatusMessageId }).IsUnique()
            .HasFilter("[StatusMessageId] IS NOT NULL");
        attempt.ToTable(table =>
        {
            table.HasCheckConstraint("CK_FeeReminderAttempts_State", FeeReminderAttemptChecks.State);
            table.HasCheckConstraint("CK_FeeReminderAttempts_Delivery", FeeReminderAttemptChecks.Delivery);
        });
    }
}

/// <summary>Keeps simulated and real-delivery attempt facts mutually consistent in storage.</summary>
internal static class FeeReminderAttemptChecks
{
    public const string State = "[State] BETWEEN 0 AND 10";

    // Simulator rows never carry provider facts; a frozen sending pair exists only for started real dispatches and their outcomes.
    public const string Delivery = "([SenderWabaId] IS NULL AND [SenderPhoneNumberId] IS NULL AND [ProviderMessageId] IS NULL AND " +
        "[StatusMessageId] IS NULL AND [DeliveryEvidence] = 0 AND [StatusConflict] = 0 AND [State] NOT IN (8, 9, 10)) OR " +
        "([SenderWabaId] IS NOT NULL AND [SenderWabaId] <> '' AND [SenderPhoneNumberId] IS NOT NULL AND [SenderPhoneNumberId] <> '' AND " +
        "[StartedAt] IS NOT NULL AND [DeliveryEvidence] BETWEEN 0 AND 15 AND " +
        "(([StatusMessageId] IS NULL AND [DeliveryEvidence] = 0) OR " +
        "([StatusMessageId] IS NOT NULL AND [StatusMessageId] <> '' AND [DeliveryEvidence] > 0)) AND " +
        "(([State] = 1 AND [CompletedAt] IS NULL AND [ProviderMessageId] IS NULL) OR " +
        "([State] = 8 AND [CompletedAt] IS NOT NULL AND [ProviderMessageId] IS NOT NULL AND [ProviderMessageId] <> '') OR " +
        "([State] IN (9, 10) AND [CompletedAt] IS NOT NULL AND [ProviderMessageId] IS NULL)))";
}
