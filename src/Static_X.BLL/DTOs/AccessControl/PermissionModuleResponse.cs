using Entity;

namespace BLL.DTOs.AccessControl;

/// <summary>A protected module and the actions that apply to it, used to draw the permission matrix.</summary>
public sealed class PermissionModuleResponse
{
    public PermissionModule Module { get; }
    public IReadOnlyList<PermissionAction> Actions { get; }

    public PermissionModuleResponse(PermissionModule module, IReadOnlyList<PermissionAction> actions)
    {
        Module = module;
        Actions = actions;
    }
}
