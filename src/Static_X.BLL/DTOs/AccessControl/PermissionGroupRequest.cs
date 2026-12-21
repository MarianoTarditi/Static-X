using System.ComponentModel.DataAnnotations;

namespace BLL.DTOs.AccessControl;

/// <summary>The name and full permission matrix of a group to create or replace.</summary>
public sealed class PermissionGroupRequest
{
    [Required]
    [StringLength(60)]
    public string Name { get; init; }

    [Required]
    [MaxLength(50)]
    public IReadOnlyList<PermissionDto> Permissions { get; init; }

    public PermissionGroupRequest(string name, IReadOnlyList<PermissionDto> permissions)
    {
        Name = name;
        Permissions = permissions;
    }
}
