namespace Entity;

/// <summary>Assigns a same-gym staff membership to a permission group.</summary>
public sealed class PermissionGroupMember
{
    public int GroupId { get; set; }
    public int GymId { get; set; }
    public string AccountId { get; set; } = string.Empty;

    public PermissionGroupMember()
    {
    }
}
