using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL;

/// <summary>Maps gym permission groups, their grants and members, and direct membership permissions.</summary>
internal static class AccessControlConfiguration
{
    /// <summary>Configures the four access-control tables with same-gym keys and restrictive deletes.</summary>
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PermissionGroup>(group =>
        {
            group.ToTable("PermissionGroups", table => table.HasCheckConstraint("CK_PermissionGroups_Gym", "[GymId] > 0"));
            group.HasKey(row => row.Id);
            group.Property(row => row.Name).HasMaxLength(60).IsRequired();
            group.HasIndex(row => new { row.GymId, row.Name }).IsUnique();
            group.HasIndex(row => row.GymId).IsUnique().HasFilter("[IsDefault] = 1").HasDatabaseName("IX_PermissionGroups_GymId_Default");
            group.HasAlternateKey(row => new { row.Id, row.GymId });
            group.HasOne<Gym>().WithMany().HasForeignKey(row => row.GymId).OnDelete(DeleteBehavior.Restrict);
            group.HasMany(row => row.Grants).WithOne().HasForeignKey(grant => grant.GroupId).OnDelete(DeleteBehavior.Cascade);
            group.HasMany(row => row.Members).WithOne().HasForeignKey(member => new { member.GroupId, member.GymId })
                .HasPrincipalKey(row => new { row.Id, row.GymId }).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<PermissionGroupGrant>(grant =>
        {
            grant.ToTable("PermissionGroupGrants", table =>
            {
                table.HasCheckConstraint("CK_PermissionGroupGrants_Module", "[Module] BETWEEN 1 AND 5");
                table.HasCheckConstraint("CK_PermissionGroupGrants_Action", "[Action] BETWEEN 1 AND 5");
            });
            grant.HasKey(row => new { row.GroupId, row.Module, row.Action });
        });
        modelBuilder.Entity<PermissionGroupMember>(member =>
        {
            member.ToTable("PermissionGroupMembers");
            member.HasKey(row => new { row.GroupId, row.AccountId });
            member.Property(row => row.AccountId).HasMaxLength(450);
            member.HasIndex(row => new { row.AccountId, row.GymId });
            member.HasOne<GymMembership>().WithMany().HasForeignKey(row => new { row.AccountId, row.GymId })
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<MembershipPermission>(permission =>
        {
            permission.ToTable("MembershipPermissions", table =>
            {
                table.HasCheckConstraint("CK_MembershipPermissions_Module", "[Module] BETWEEN 1 AND 5");
                table.HasCheckConstraint("CK_MembershipPermissions_Action", "[Action] BETWEEN 1 AND 5");
            });
            permission.HasKey(row => new { row.AccountId, row.GymId, row.Module, row.Action });
            permission.Property(row => row.AccountId).HasMaxLength(450);
            permission.HasOne<GymMembership>().WithMany().HasForeignKey(row => new { row.AccountId, row.GymId })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
