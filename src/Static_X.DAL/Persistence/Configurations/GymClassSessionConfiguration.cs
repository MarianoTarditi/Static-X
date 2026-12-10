using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

internal static class GymClassSessionConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<GymClassSession>(session =>
        {
            session.HasKey(s => s.Id);
            session.HasAlternateKey(s => new { s.GymId, s.Id });
            session.Property(s => s.Id).ValueGeneratedNever();
            session.Property(s => s.Revision).IsConcurrencyToken().ValueGeneratedNever();
            session.Property(s => s.Name).HasMaxLength(120).IsRequired();
            session.Property(s => s.Room).HasMaxLength(120);
            session.Property(s => s.TrainerAccountId).HasMaxLength(450).IsRequired();
            // UTC ticks keep full timestamp precision and translate ordered comparisons on both SQL Server and SQLite.
            session.Property(s => s.StartsAt).HasConversion(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
            session.Property(s => s.EndsAt).HasConversion(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
            session.HasOne<GymMembership>().WithMany().HasForeignKey(s => new { s.TrainerAccountId, s.GymId })
                .OnDelete(DeleteBehavior.Restrict);
            session.HasIndex(s => new { s.TrainerAccountId, s.GymId, s.IsCancelled, s.StartsAt });
            session.ToTable("GymClassSessions", table =>
            {
                table.HasCheckConstraint("CK_GymClassSessions_Interval",
                    "[StartsAt] >= 0 AND [EndsAt] <= 3155378975999999999 AND [StartsAt] < [EndsAt]");
                table.HasCheckConstraint("CK_GymClassSessions_Capacity", "[Capacity] BETWEEN 1 AND 10000");
                table.HasCheckConstraint("CK_GymClassSessions_Revision", "[Revision] <> '00000000-0000-0000-0000-000000000000'");
            });
        });
    }
}
