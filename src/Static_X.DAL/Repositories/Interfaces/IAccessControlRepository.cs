using DAL.Repositories.Models;
using Entity;

namespace DAL.Repositories.Interfaces;

// Gym and actor identifiers must come from the trusted session, never from request bodies.
public interface IAccessControlRepository
{
    Task<IReadOnlyList<PermissionGroup>> ListGroupsAsync(int gymId, string defaultName, IReadOnlyList<PermissionGroupGrant> defaultGrants,
        DateTime now, CancellationToken ct);
    Task<(AccessChangeOutcome Outcome, int GroupId)> CreateGroupAsync(int gymId, string name, IReadOnlyList<PermissionGroupGrant> grants,
        DateTime now, CancellationToken ct);
    Task<AccessChangeOutcome> UpdateGroupAsync(int gymId, int groupId, string name, IReadOnlyList<PermissionGroupGrant> grants,
        CancellationToken ct);
    Task<AccessChangeOutcome> DeleteGroupAsync(int gymId, int groupId, CancellationToken ct);
    Task<IReadOnlyList<GymStaffProjection>> ListStaffAsync(int gymId, CancellationToken ct);
    Task<AccessChangeOutcome> SetStaffPermissionsAsync(int gymId, string accountId, IReadOnlyList<int> groupIds,
        IReadOnlyList<MembershipPermission> permissions, CancellationToken ct);
    Task<AccessChangeOutcome> SetStaffBlockedAsync(int gymId, string actorAccountId, string accountId, bool blocked, CancellationToken ct);
    Task<StaffGrantSnapshot> ReadGrantsAsync(int gymId, string accountId, CancellationToken ct);
}
