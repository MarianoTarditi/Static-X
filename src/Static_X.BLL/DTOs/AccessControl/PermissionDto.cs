using Entity;

namespace BLL.DTOs.AccessControl;

/// <summary>One module and action pair in a request or response.</summary>
public sealed class PermissionDto
{
    public PermissionModule Module { get; init; }
    public PermissionAction Action { get; init; }

    public PermissionDto(PermissionModule module, PermissionAction action)
    {
        Module = module;
        Action = action;
    }
}
