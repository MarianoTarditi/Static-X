using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

internal static class GymLogoConfiguration
{
    internal static void Configure(ModelBuilder modelBuilder, bool sqlServer)
    {
        modelBuilder.Entity<GymLogo>(logo =>
        {
            logo.ToTable("GymLogos", table =>
                table.HasCheckConstraint("CK_GymLogos_ContentSize", sqlServer
                    ? "DATALENGTH([Content]) BETWEEN 1 AND 1048576"
                    : "length([Content]) BETWEEN 1 AND 1048576"));
            logo.HasKey(value => value.GymId);
            logo.Property(value => value.GymId).ValueGeneratedNever();
            logo.Property(value => value.MediaType).HasMaxLength(10).IsUnicode(false);
            logo.HasOne<Gym>().WithOne().HasForeignKey<GymLogo>(value => value.GymId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
