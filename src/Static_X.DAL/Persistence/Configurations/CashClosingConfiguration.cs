using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

internal static class CashClosingConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CashClosing>(closing =>
        {
            closing.ToTable("CashClosings", table => table.HasCheckConstraint("CK_CashClosings_Amounts",
                "[ExpectedCashCents] >= 0 AND [CountedCashCents] >= 0 AND ([ExpectedCashCents] = [CountedCashCents] OR ([Explanation] IS NOT NULL AND [Explanation] <> ''))"));
            closing.HasKey(row => new { row.GymId, row.BusinessDate });
            closing.HasIndex(row => new { row.GymId, row.RequestKey }).IsUnique();
            closing.Property(row => row.ClosedBy).HasMaxLength(450);
            closing.Property(row => row.Explanation).HasMaxLength(500);
            closing.HasOne<GymMembership>().WithMany().HasForeignKey(row => new { AccountId = row.ClosedBy, row.GymId })
                .OnDelete(DeleteBehavior.Restrict);
            closing.HasMany(row => row.Methods).WithOne().HasForeignKey(row => new { row.GymId, row.BusinessDate })
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<CashClosingMethod>(method =>
        {
            method.ToTable("CashClosingMethods", table => table.HasCheckConstraint("CK_CashClosingMethods_Totals",
                "[Method] IN (1, 2, 3) AND [ValidCount] >= 0 AND [ValidCents] >= 0 AND [VoidCount] >= 0 AND [VoidCents] >= 0"));
            method.HasKey(row => new { row.GymId, row.BusinessDate, row.Method });
        });
    }
}
