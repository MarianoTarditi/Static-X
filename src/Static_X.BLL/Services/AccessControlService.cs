using BLL.DTOs.AccessControl;
using BLL.Exceptions;
using BLL.Services.Interfaces;
using DAL.Repositories.Interfaces;
using Entity;

namespace BLL;

/// <summary>Validates and applies gym permission groups, staff assignments and blocking, and resolves effective staff permissions.</summary>
public sealed class AccessControlService : IAccessControlService
{
    private readonly IAccessControlRepository repository;
    private readonly TimeProvider clock;

    /// <summary>Receives the access-control repository and the clock used for creation dates.</summary>
    public AccessControlService(IAccessControlRepository repository, TimeProvider clock)
    {
        this.repository = repository;
        this.clock = clock;
    }

    /// <summary>Returns every protected module with the actions that apply to it.</summary>
    public IReadOnlyList<PermissionModuleResponse> GetCatalog() =>
        PermissionCatalog.Modules.Select(m => new PermissionModuleResponse(m.Module, m.Actions, m.Actions
            .Select(action => new PermissionImplicationResponse(action,
                PermissionCatalog.ImpliedBy(m.Module, action).Select(p => new PermissionDto(p.Module, p.Action)).ToArray()))
            .Where(implication => implication.Implies.Count > 0).ToArray())).ToArray();

    /// <summary>Lists the gym groups, creating the default trainer group the first time.</summary>
    public async Task<IReadOnlyList<PermissionGroupResponse>> ListGroupsAsync(int gymId, AccountRole actorRole, CancellationToken ct = default)
    {
        RequireAdministrator(gymId, actorRole);
        var groups = await repository.ListGroupsAsync(gymId, PermissionCatalog.DefaultGroupName, DefaultGrants(), UtcNow(), ct);
        return groups.Select(Map).ToArray();
    }

    /// <summary>Validates the name and matrix before adding a new group.</summary>
    public async Task<PermissionGroupResponse> CreateGroupAsync(int gymId, AccountRole actorRole, PermissionGroupRequest request, CancellationToken ct = default)
    {
        RequireAdministrator(gymId, actorRole);
        var (name, grants) = ValidateGroup(request);
        var (outcome, id) = await repository.CreateGroupAsync(gymId, name, grants, UtcNow(), ct);
        ThrowOnFailure(outcome);
        return await FindGroupAsync(gymId, id, ct);
    }

    /// <summary>Validates the name and matrix before replacing an existing group.</summary>
    public async Task<PermissionGroupResponse> UpdateGroupAsync(int gymId, AccountRole actorRole, int groupId, PermissionGroupRequest request,
        CancellationToken ct = default)
    {
        RequireAdministrator(gymId, actorRole);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(groupId);
        var (name, grants) = ValidateGroup(request);
        ThrowOnFailure(await repository.UpdateGroupAsync(gymId, groupId, name, grants, ct));
        return await FindGroupAsync(gymId, groupId, ct);
    }

    /// <summary>Deletes a group that is not the default one and has no members.</summary>
    public async Task DeleteGroupAsync(int gymId, AccountRole actorRole, int groupId, CancellationToken ct = default)
    {
        RequireAdministrator(gymId, actorRole);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(groupId);
        ThrowOnFailure(await repository.DeleteGroupAsync(gymId, groupId, ct));
    }

    /// <summary>Lists active gym administrators and trainers, marking the actor and trainers that use the default group.</summary>
    public async Task<IReadOnlyList<GymStaffResponse>> ListStaffAsync(int gymId, AccountRole actorRole, string actorAccountId, CancellationToken ct = default)
    {
        RequireAdministrator(gymId, actorRole);
        RequireAccountId(actorAccountId);
        var staff = await repository.ListStaffAsync(gymId, ct);
        return staff.Select(s => new GymStaffResponse(s.AccountId, s.Email, s.FirstName, s.LastName, s.Role, s.IsEnabled, s.IsAccepted, s.IsBlocked,
            s.AccountId == actorAccountId, s.Role == AccountRole.Trainer && s.GroupIds.Count == 0 && s.DirectPermissions.Count == 0,
            s.GroupIds, s.DirectPermissions.Select(p => new PermissionDto(p.Module, p.Action)).ToArray())).ToArray();
    }

    /// <summary>Validates and replaces a trainer's groups and direct permissions.</summary>
    public async Task SetStaffPermissionsAsync(int gymId, AccountRole actorRole, string accountId, StaffPermissionsRequest request,
        CancellationToken ct = default)
    {
        RequireAdministrator(gymId, actorRole);
        RequireAccountId(accountId);
        ArgumentNullException.ThrowIfNull(request);
        if (request.GroupIds is null || request.GroupIds.Count > 50 || request.GroupIds.Any(id => id <= 0))
            throw new ArgumentException("Invalid groups.", nameof(request));
        var permissions = ValidatePermissions(request.Permissions)
            .Select(p => new MembershipPermission { AccountId = accountId, GymId = gymId, Module = p.Module, Action = p.Action }).ToArray();
        var outcome = await repository.SetStaffPermissionsAsync(gymId, accountId, request.GroupIds.Distinct().ToArray(), permissions, ct);
        if (outcome == AccessChangeOutcome.Conflict) throw new ArgumentException("Unknown group.", nameof(request));
        ThrowOnFailure(outcome);
    }

    /// <summary>Blocks or restores a same-gym administrator or trainer, applying the self and last-administrator rules.</summary>
    public async Task SetStaffBlockedAsync(int gymId, AccountRole actorRole, string actorAccountId, string accountId, bool blocked,
        CancellationToken ct = default)
    {
        RequireAdministrator(gymId, actorRole);
        RequireAccountId(actorAccountId);
        RequireAccountId(accountId);
        ThrowOnFailure(await repository.SetStaffBlockedAsync(gymId, actorAccountId, accountId, blocked, ct));
    }

    /// <summary>Returns every concrete action the selected staff member can use; administrators always hold the whole catalog.</summary>
    public async Task<IReadOnlyList<PermissionDto>> GetEffectivePermissionsAsync(int gymId, AccountRole actorRole, string accountId,
        CancellationToken ct = default) =>
        (await ResolveAsync(gymId, actorRole, accountId, ct)).Select(p => new PermissionDto(p.Module, p.Action)).ToArray();

    /// <summary>Checks one module and action against the effective permissions of the selected staff member.</summary>
    public async Task<bool> HasPermissionAsync(int gymId, AccountRole actorRole, string accountId, PermissionModule module, PermissionAction action,
        CancellationToken ct = default)
    {
        if (!PermissionCatalog.IsApplicable(module, action)) return false;
        return (await ResolveAsync(gymId, actorRole, accountId, ct)).Contains((module, action));
    }

    /// <summary>Computes effective permissions: everything for administrators, and for trainers the union of groups and direct grants, or the default group when nothing is assigned.</summary>
    private async Task<IReadOnlyList<(PermissionModule Module, PermissionAction Action)>> ResolveAsync(int gymId, AccountRole actorRole, string accountId,
        CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
        RequireAccountId(accountId);
        if (actorRole == AccountRole.GymAdmin) return PermissionCatalog.Everything;
        if (actorRole != AccountRole.Trainer) return Array.Empty<(PermissionModule, PermissionAction)>();
        var snapshot = await repository.ReadGrantsAsync(gymId, accountId, ct);
        if (!snapshot.MembershipFound) return Array.Empty<(PermissionModule, PermissionAction)>();
        var grants = snapshot.HasAssignments
            ? snapshot.Grants.Select(g => (g.Module, g.Action))
            : snapshot.DefaultGroupGrants?.Select(g => (g.Module, g.Action)) ?? PermissionCatalog.DefaultTrainerGrants;
        return PermissionCatalog.Expand(grants);
    }

    /// <summary>Reads one group of the gym after a write.</summary>
    private async Task<PermissionGroupResponse> FindGroupAsync(int gymId, int groupId, CancellationToken ct)
    {
        var groups = await repository.ListGroupsAsync(gymId, PermissionCatalog.DefaultGroupName, DefaultGrants(), UtcNow(), ct);
        return Map(groups.SingleOrDefault(g => g.Id == groupId) ?? throw new KeyNotFoundException());
    }

    /// <summary>Normalizes the group name and validates its matrix.</summary>
    private static (string Name, IReadOnlyList<PermissionGroupGrant> Grants) ValidateGroup(PermissionGroupRequest? request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var name = string.Join(' ', (request.Name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (name.Length is < 2 or > 60 || name.Any(char.IsControl)) throw new ArgumentException("Invalid group name.", nameof(request));
        var grants = ValidatePermissions(request.Permissions).Select(p => new PermissionGroupGrant { Module = p.Module, Action = p.Action }).ToArray();
        return (name, grants);
    }

    /// <summary>Rejects missing, unknown or non-applicable pairs and removes duplicates.</summary>
    private static IReadOnlyList<(PermissionModule Module, PermissionAction Action)> ValidatePermissions(IReadOnlyList<PermissionDto>? permissions)
    {
        if (permissions is null || permissions.Count > 50) throw new ArgumentException("Invalid permissions.", nameof(permissions));
        if (permissions.Any(p => p is null || !PermissionCatalog.IsApplicable(p.Module, p.Action)))
            throw new ArgumentException("Invalid permission.", nameof(permissions));
        return permissions.Select(p => (p.Module, p.Action)).Distinct().OrderBy(p => p.Module.Value).ThenBy(p => p.Action.Value).ToArray();
    }

    /// <summary>Maps a persisted group to its response.</summary>
    private static PermissionGroupResponse Map(PermissionGroup group) => new(group.Id, group.Name, group.IsDefault, group.Members.Count,
        group.Grants.OrderBy(g => g.Module.Value).ThenBy(g => g.Action.Value).Select(g => new PermissionDto(g.Module, g.Action)).ToArray());

    /// <summary>Builds the default trainer group grants.</summary>
    private static IReadOnlyList<PermissionGroupGrant> DefaultGrants() =>
        PermissionCatalog.DefaultTrainerGrants.Select(g => new PermissionGroupGrant { Module = g.Module, Action = g.Action }).ToArray();

    /// <summary>Requires a selected gym administrator in a valid gym.</summary>
    private static void RequireAdministrator(int gymId, AccountRole actorRole)
    {
        if (actorRole != AccountRole.GymAdmin) throw new UnauthorizedAccessException();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(gymId);
    }

    /// <summary>Requires a bounded opaque account identifier.</summary>
    private static void RequireAccountId(string? accountId)
    {
        if (string.IsNullOrWhiteSpace(accountId) || accountId.Length > 450) throw new ArgumentException("Invalid account identifier.", nameof(accountId));
    }

    /// <summary>Turns a refused outcome into the matching exception.</summary>
    private static void ThrowOnFailure(AccessChangeOutcome outcome)
    {
        if (outcome == AccessChangeOutcome.Applied) return;
        if (outcome == AccessChangeOutcome.NotFound) throw new KeyNotFoundException();
        throw new AccessChangeRejectedException(outcome);
    }

    /// <summary>Reads the current UTC time from the injected clock.</summary>
    private DateTime UtcNow() => clock.GetUtcNow().UtcDateTime;
}
