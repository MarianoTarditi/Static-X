using BLL.DTOs.AccessControl;
using Entity;

namespace BLL.Services.Interfaces;

public interface IAccessControlService
{
    IReadOnlyList<PermissionModuleResponse> GetCatalog();
    Task<IReadOnlyList<PermissionGroupResponse>> ListGroupsAsync(int gymId, AccountRole actorRole, CancellationToken ct = default);
    Task<PermissionGroupResponse> CreateGroupAsync(int gymId, AccountRole actorRole, PermissionGroupRequest request, CancellationToken ct = default);
    Task<PermissionGroupResponse> UpdateGroupAsync(int gymId, AccountRole actorRole, int groupId, PermissionGroupRequest request,
        CancellationToken ct = default);
    Task DeleteGroupAsync(int gymId, AccountRole actorRole, int groupId, CancellationToken ct = default);
    Task<IReadOnlyList<GymStaffResponse>> ListStaffAsync(int gymId, AccountRole actorRole, string actorAccountId, CancellationToken ct = default);
    Task SetStaffPermissionsAsync(int gymId, AccountRole actorRole, string accountId, StaffPermissionsRequest request,
        CancellationToken ct = default);
    Task SetStaffBlockedAsync(int gymId, AccountRole actorRole, string actorAccountId, string accountId, bool blocked,
        CancellationToken ct = default);
    Task<IReadOnlyList<PermissionDto>> GetEffectivePermissionsAsync(int gymId, AccountRole actorRole, string accountId,
        CancellationToken ct = default);
    Task<bool> HasPermissionAsync(int gymId, AccountRole actorRole, string accountId, PermissionModule module, PermissionAction action,
        CancellationToken ct = default);
}
