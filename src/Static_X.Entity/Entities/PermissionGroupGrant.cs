namespace Entity;

/// <summary>One module and action pair granted by a permission group.</summary>
public sealed class PermissionGroupGrant
{
    public int GroupId { get; set; }
    public PermissionModule Module { get; set; } = null!;
    public PermissionAction Action { get; set; } = null!;

    public PermissionGroupGrant()
    {
    }
}
