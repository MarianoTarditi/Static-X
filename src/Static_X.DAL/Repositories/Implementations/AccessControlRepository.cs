using DAL.Repositories.Interfaces;
using DAL.Repositories.Models;
using Entity;
using Microsoft.EntityFrameworkCore;

namespace DAL.Repositories.Implementation;

/// <summary>Persists gym permission groups, staff assignments, direct permissions and staff blocking under the tenant mutex.</summary>
public sealed class AccessControlRepository : IAccessControlRepository
{
    private readonly StaticXDbContext context;

    /// <summary>Receives the shared context used for every access-control read and write.</summary>
    public AccessControlRepository(StaticXDbContext context)
    {
        this.context = context;
    }

    /// <summary>Creates the gym default group once when missing and returns every gym group with its grants and members.</summary>
    public async Task<IReadOnlyList<PermissionGroup>> ListGroupsAsync(int gymId, string defaultName,
        IReadOnlyList<PermissionGroupGrant> defaultGrants, DateTime now, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        if (!await context.PermissionGroups.AnyAsync(g => g.GymId == gymId && g.IsDefault, ct))
        {
            await using var transaction = await context.Database.BeginTransactionAsync(ct);
            if (await TenantAccountLock.AcquireAsync(context, gymId, ct) != 1) return Array.Empty<PermissionGroup>();
            if (!await context.PermissionGroups.AnyAsync(g => g.GymId == gymId && g.IsDefault, ct))
            {
                var name = defaultName;
                if (await context.PermissionGroups.AnyAsync(g => g.GymId == gymId && g.Name == name, ct)) name = defaultName + " (predeterminado)";
                context.PermissionGroups.Add(new PermissionGroup
                {
                    GymId = gymId,
                    Name = name,
                    IsDefault = true,
                    CreatedAtUtc = now,
                    Grants = defaultGrants.Select(g => new PermissionGroupGrant { Module = g.Module, Action = g.Action }).ToList()
                });
                await context.SaveChangesAsync(ct);
            }
            await transaction.CommitAsync(ct);
            context.ChangeTracker.Clear();
        }
        return await context.PermissionGroups.AsNoTracking().AsSplitQuery()
            .Include(g => g.Grants).Include(g => g.Members)
            .Where(g => g.GymId == gymId)
            .OrderByDescending(g => g.IsDefault).ThenBy(g => g.Name)
            .ToListAsync(ct);
    }

    /// <summary>Adds a uniquely named group with its grants in the gym, refusing duplicate names.</summary>
    public async Task<(AccessChangeOutcome Outcome, int GroupId)> CreateGroupAsync(int gymId, string name,
        IReadOnlyList<PermissionGroupGrant> grants, DateTime now, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        if (await TenantAccountLock.AcquireAsync(context, gymId, ct) != 1) return (AccessChangeOutcome.NotFound, 0);
        if (await context.PermissionGroups.AnyAsync(g => g.GymId == gymId && g.Name == name, ct)) return (AccessChangeOutcome.Conflict, 0);
        var group = new PermissionGroup
        {
            GymId = gymId,
            Name = name,
            CreatedAtUtc = now,
            Grants = grants.Select(g => new PermissionGroupGrant { Module = g.Module, Action = g.Action }).ToList()
        };
        context.PermissionGroups.Add(group);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (AccessChangeOutcome.Applied, group.Id);
    }

    /// <summary>Renames a same-gym group and replaces its whole permission matrix.</summary>
    public async Task<AccessChangeOutcome> UpdateGroupAsync(int gymId, int groupId, string name, IReadOnlyList<PermissionGroupGrant> grants,
        CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        if (await TenantAccountLock.AcquireAsync(context, gymId, ct) != 1) return AccessChangeOutcome.NotFound;
        var group = await context.PermissionGroups.Include(g => g.Grants).SingleOrDefaultAsync(g => g.GymId == gymId && g.Id == groupId, ct);
        if (group is null) return AccessChangeOutcome.NotFound;
        if (await context.PermissionGroups.AnyAsync(g => g.GymId == gymId && g.Id != groupId && g.Name == name, ct)) return AccessChangeOutcome.Conflict;
        group.Name = name;
        context.PermissionGroupGrants.RemoveRange(group.Grants);
        await context.SaveChangesAsync(ct);
        context.PermissionGroupGrants.AddRange(grants.Select(g => new PermissionGroupGrant { GroupId = groupId, Module = g.Module, Action = g.Action }));
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return AccessChangeOutcome.Applied;
    }

    /// <summary>Deletes a same-gym group only when it is not the default group and has no members, so no permission is removed implicitly.</summary>
    public async Task<AccessChangeOutcome> DeleteGroupAsync(int gymId, int groupId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        if (await TenantAccountLock.AcquireAsync(context, gymId, ct) != 1) return AccessChangeOutcome.NotFound;
        var group = await context.PermissionGroups.Include(g => g.Grants).SingleOrDefaultAsync(g => g.GymId == gymId && g.Id == groupId, ct);
        if (group is null) return AccessChangeOutcome.NotFound;
        if (group.IsDefault || await context.PermissionGroupMembers.AnyAsync(m => m.GroupId == groupId, ct)) return AccessChangeOutcome.Conflict;
        context.PermissionGroups.Remove(group);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return AccessChangeOutcome.Applied;
    }

    /// <summary>Lists active gym administrators and trainers (accepted, unblocked and with an enabled person) with safe person fields, group ids and direct permissions.</summary>
    public async Task<IReadOnlyList<GymStaffProjection>> ListStaffAsync(int gymId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        var rows = await (from m in context.GymMemberships.AsNoTracking()
                          join u in context.Users.AsNoTracking() on m.AccountId equals u.Id
                          where m.GymId == gymId && (m.Role == AccountRole.GymAdmin || m.Role == AccountRole.Trainer) &&
                              m.IsAccepted && m.IsEnabled && !m.IsBlocked && u.IsEnabled
                          select new { u.Id, u.Email, u.FirstName, u.LastName, m.Role, m.IsEnabled, m.IsAccepted, m.IsBlocked })
            .ToListAsync(ct);
        var members = await context.PermissionGroupMembers.AsNoTracking().Where(m => m.GymId == gymId).ToListAsync(ct);
        var direct = await context.MembershipPermissions.AsNoTracking().Where(p => p.GymId == gymId).ToListAsync(ct);
        return rows
            .OrderBy(r => r.Role.Value).ThenBy(r => r.LastName).ThenBy(r => r.FirstName).ThenBy(r => r.Email)
            .Select(r => new GymStaffProjection(r.Id, r.Email ?? string.Empty, r.FirstName, r.LastName, r.Role, r.IsEnabled, r.IsAccepted, r.IsBlocked,
                members.Where(m => m.AccountId == r.Id).Select(m => m.GroupId).Order().ToArray(),
                direct.Where(p => p.AccountId == r.Id).OrderBy(p => p.Module.Value).ThenBy(p => p.Action.Value).ToArray()))
            .ToArray();
    }

    /// <summary>Replaces the groups and direct permissions of an active same-gym trainer; unknown or foreign groups are refused.</summary>
    public async Task<AccessChangeOutcome> SetStaffPermissionsAsync(int gymId, string accountId, IReadOnlyList<int> groupIds,
        IReadOnlyList<MembershipPermission> permissions, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        if (await TenantAccountLock.AcquireAsync(context, gymId, ct) != 1) return AccessChangeOutcome.NotFound;
        if (!await context.GymMemberships.AnyAsync(m => m.GymId == gymId && m.AccountId == accountId && m.Role == AccountRole.Trainer &&
                m.IsAccepted && m.IsEnabled && !m.IsBlocked && context.Users.Any(u => u.Id == accountId && u.IsEnabled), ct))
            return AccessChangeOutcome.NotFound;
        var ids = groupIds.Distinct().ToArray();
        if (await context.PermissionGroups.CountAsync(g => g.GymId == gymId && ids.Contains(g.Id), ct) != ids.Length)
            return AccessChangeOutcome.Conflict;
        context.PermissionGroupMembers.RemoveRange(await context.PermissionGroupMembers
            .Where(m => m.GymId == gymId && m.AccountId == accountId).ToListAsync(ct));
        context.MembershipPermissions.RemoveRange(await context.MembershipPermissions
            .Where(p => p.GymId == gymId && p.AccountId == accountId).ToListAsync(ct));
        await context.SaveChangesAsync(ct);
        context.PermissionGroupMembers.AddRange(ids.Select(id => new PermissionGroupMember { GroupId = id, GymId = gymId, AccountId = accountId }));
        context.MembershipPermissions.AddRange(permissions.Select(p => new MembershipPermission
        {
            AccountId = accountId,
            GymId = gymId,
            Module = p.Module,
            Action = p.Action
        }));
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return AccessChangeOutcome.Applied;
    }

    /// <summary>Blocks or restores a same-gym administrator or trainer membership, never the actor's own and never the last active administrator.</summary>
    public async Task<AccessChangeOutcome> SetStaffBlockedAsync(int gymId, string actorAccountId, string accountId, bool blocked,
        CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        if (await TenantAccountLock.AcquireAsync(context, gymId, ct) != 1) return AccessChangeOutcome.NotFound;
        var membership = await context.GymMemberships.AsNoTracking().SingleOrDefaultAsync(m => m.AccountId == accountId && m.GymId == gymId &&
            (m.Role == AccountRole.GymAdmin || m.Role == AccountRole.Trainer), ct);
        if (membership is null) return AccessChangeOutcome.NotFound;
        if (string.Equals(accountId, actorAccountId, StringComparison.Ordinal)) return AccessChangeOutcome.SelfChange;
        if (membership.StudentAccessSuspended || membership.IsEnabled != (membership.IsAccepted && !membership.IsBlocked))
            return AccessChangeOutcome.Conflict;
        if (membership.IsBlocked == blocked)
        {
            await transaction.CommitAsync(ct);
            return AccessChangeOutcome.Applied;
        }
        if (blocked && membership.Role == AccountRole.GymAdmin && !await context.GymMemberships.AnyAsync(m => m.GymId == gymId &&
                m.AccountId != accountId && m.Role == AccountRole.GymAdmin && m.IsEnabled && m.IsAccepted && !m.IsBlocked, ct))
            return AccessChangeOutcome.LastAdministrator;
        var revision = Guid.NewGuid();
        var admitted = !blocked && membership.IsAccepted;
        DateTime? blockedAt = blocked ? DateTime.UtcNow : null;
        var updated = await context.GymMemberships.Where(m => m.AccountId == accountId && m.GymId == gymId && m.Revision == membership.Revision)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.IsEnabled, admitted).SetProperty(m => m.IsBlocked, blocked)
                .SetProperty(m => m.BlockedAt, blockedAt).SetProperty(m => m.Revision, revision), ct);
        if (updated != 1) throw new DbUpdateConcurrencyException("The staff membership changed concurrently.");
        await transaction.CommitAsync(ct);
        return AccessChangeOutcome.Applied;
    }

    /// <summary>Reads the union of group and direct grants of a same-gym trainer and the stored default group grants.</summary>
    public async Task<StaffGrantSnapshot> ReadGrantsAsync(int gymId, string accountId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        if (!await context.GymMemberships.AsNoTracking().AnyAsync(m => m.GymId == gymId && m.AccountId == accountId && m.Role == AccountRole.Trainer, ct))
            return new StaffGrantSnapshot(false, false, Array.Empty<MembershipPermission>(), null);
        var groupGrants = await (from member in context.PermissionGroupMembers.AsNoTracking()
                                 join grant in context.PermissionGroupGrants.AsNoTracking() on member.GroupId equals grant.GroupId
                                 where member.GymId == gymId && member.AccountId == accountId
                                 select new { grant.Module, grant.Action }).ToListAsync(ct);
        var direct = await context.MembershipPermissions.AsNoTracking()
            .Where(p => p.GymId == gymId && p.AccountId == accountId).Select(p => new { p.Module, p.Action }).ToListAsync(ct);
        var hasAssignments = direct.Count > 0 || await context.PermissionGroupMembers.AsNoTracking()
            .AnyAsync(m => m.GymId == gymId && m.AccountId == accountId, ct);
        List<MembershipPermission>? defaults = null;
        if (!hasAssignments)
        {
            var group = await context.PermissionGroups.AsNoTracking().Include(g => g.Grants)
                .SingleOrDefaultAsync(g => g.GymId == gymId && g.IsDefault, ct);
            defaults = group?.Grants.Select(g => new MembershipPermission { AccountId = accountId, GymId = gymId, Module = g.Module, Action = g.Action }).ToList();
        }
        var grants = groupGrants.Concat(direct)
            .Select(g => new MembershipPermission { AccountId = accountId, GymId = gymId, Module = g.Module, Action = g.Action })
            .ToList();
        return new StaffGrantSnapshot(true, hasAssignments, grants, defaults);
    }
}
