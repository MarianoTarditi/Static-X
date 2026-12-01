using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

public static class GymSubscriptionConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GymSubscription>(state =>
        {
            state.HasKey(s => s.GymId);
            state.Property(s => s.Revision).IsConcurrencyToken().ValueGeneratedNever();
            state.HasOne<Gym>().WithOne().HasForeignKey<GymSubscription>(s => s.GymId).OnDelete(DeleteBehavior.Restrict);
            state.ToTable("GymSubscriptions", table =>
            {
                table.HasCheckConstraint("CK_GymSubscriptions_Amounts", "[MonthlyPriceCents] >= 0 AND [PausedTicks] >= 0 AND [NextSequence] >= 0");
                table.HasCheckConstraint("CK_GymSubscriptions_Start", "[SuspendedAtUtc] IS NULL OR [StartedAtUtc] IS NOT NULL");
            });
        });
        modelBuilder.Entity<GymSubscriptionEntry>(entry =>
        {
            entry.HasKey(e => e.Id);
            entry.Property(e => e.Kind).HasMaxLength(16).IsRequired();
            entry.Property(e => e.ActorId).HasMaxLength(450).IsRequired();
            entry.Property(e => e.Fingerprint).HasMaxLength(64).IsRequired();
            entry.HasOne<Gym>().WithMany().HasForeignKey(e => e.GymId).OnDelete(DeleteBehavior.Restrict);
            entry.HasOne<IdentityAccount>().WithMany().HasForeignKey(e => e.ActorId).OnDelete(DeleteBehavior.Restrict);
            entry.HasIndex(e => new { e.GymId, e.PeriodSequence }).IsUnique().HasFilter("[PeriodSequence] IS NOT NULL");
            entry.HasIndex(e => new { e.GymId, e.RequestKey }).IsUnique().HasFilter("[RequestKey] IS NOT NULL");
            entry.HasIndex(e => new { e.GymId, e.RecordedAtUtc });
            entry.ToTable("GymSubscriptionEntries", table =>
            {
                table.HasCheckConstraint("CK_GymSubscriptionEntries_Kind", "[Kind] IN ('Charge','Payment','Price','Enable','Suspend','Resume')");
                table.HasCheckConstraint("CK_GymSubscriptionEntries_Amounts", "[AmountCents] >= 0 AND [ResultDebtCents] >= 0");
                table.HasCheckConstraint("CK_GymSubscriptionEntries_Period", "([Kind] = 'Charge' AND [PeriodSequence] IS NOT NULL AND [PeriodSequence] >= 0 AND [PeriodStartUtc] IS NOT NULL AND [PeriodEndUtc] IS NOT NULL AND [PeriodEndUtc] > [PeriodStartUtc] AND [AmountCents] > 0) OR ([Kind] <> 'Charge' AND [PeriodSequence] IS NULL)");
            });
        });
    }
}
