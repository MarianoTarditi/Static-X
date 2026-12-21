using System.ComponentModel.DataAnnotations;

namespace BLL.DTOs.AccessControl;

/// <summary>The complete set of groups and direct permissions to assign to a trainer.</summary>
public sealed class StaffPermissionsRequest
{
    [Required]
    [MaxLength(50)]
    public IReadOnlyList<int> GroupIds { get; init; }

    [Required]
    [MaxLength(50)]
    public IReadOnlyList<PermissionDto> Permissions { get; init; }

    public StaffPermissionsRequest(IReadOnlyList<int> groupIds, IReadOnlyList<PermissionDto> permissions)
    {
        GroupIds = groupIds;
        Permissions = permissions;
    }
}
