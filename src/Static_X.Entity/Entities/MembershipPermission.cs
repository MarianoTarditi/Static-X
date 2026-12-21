namespace Entity;

/// <summary>An exceptional module and action pair granted directly to one staff membership, outside any group.</summary>
public sealed class MembershipPermission
{
    public string AccountId { get; set; } = string.Empty;
    public int GymId { get; set; }
    public PermissionModule Module { get; set; } = null!;
    public PermissionAction Action { get; set; } = null!;

    public MembershipPermission()
    {
    }
}
