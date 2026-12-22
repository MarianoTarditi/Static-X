using Entity;

namespace BLL.DTOs.AccessControl;

/// <summary>The permissions that granting one action of a module brings along automatically.</summary>
public sealed class PermissionImplicationResponse
{
    public PermissionAction Action { get; }
    public IReadOnlyList<PermissionDto> Implies { get; }

    public PermissionImplicationResponse(PermissionAction action, IReadOnlyList<PermissionDto> implies)
    {
        Action = action;
        Implies = implies;
    }
}
