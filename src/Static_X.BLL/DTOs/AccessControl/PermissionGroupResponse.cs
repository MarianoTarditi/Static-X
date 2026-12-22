namespace BLL.DTOs.AccessControl;

/// <summary>A gym permission group with its matrix and member count.</summary>
public sealed class PermissionGroupResponse
{
    public int Id { get; }
    public string Name { get; }
    public bool IsDefault { get; }
    public int MemberCount { get; }
    public IReadOnlyList<PermissionDto> Permissions { get; }

    public PermissionGroupResponse(int id, string name, bool isDefault, int memberCount, IReadOnlyList<PermissionDto> permissions)
    {
        Id = id;
        Name = name;
        IsDefault = isDefault;
        MemberCount = memberCount;
        Permissions = permissions;
    }
}
