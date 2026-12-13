using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

internal static class GymTrialRequestConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        var trial = modelBuilder.Entity<GymTrialRequest>();
        trial.ToTable("GymTrialRequests");
        trial.HasKey(row => row.Id);
        trial.Property(row => row.Id).ValueGeneratedNever();
        trial.Property(row => row.GymName).HasMaxLength(200).IsRequired();
        trial.Property(row => row.WhatsApp).HasMaxLength(16).IsRequired();
        trial.HasIndex(row => new { row.CreatedAtUtc, row.Id });
    }
}
