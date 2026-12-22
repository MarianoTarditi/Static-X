namespace Entity;

/// <summary>A named set of permissions that a gym administrator assigns to staff of the same gym; it plays the role of an RBAC role.</summary>
public sealed class PermissionGroup
{
    public int Id { get; set; }
    public int GymId { get; set; }
    public string Name { get; set; } = string.Empty;
    // The gym's automatic group: it cannot be deleted and applies to staff without any explicit assignment.
    public bool IsDefault { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public List<PermissionGroupGrant> Grants { get; set; } = new();
    public List<PermissionGroupMember> Members { get; set; } = new();

    public PermissionGroup()
    {
    }
}
