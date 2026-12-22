using Entity;

namespace BLL.DTOs.AccessControl;

/// <summary>A protected module and the actions that apply to it with what each one implies, used to draw the permission matrix.</summary>
public sealed class PermissionModuleResponse
{
    public PermissionModule Module { get; }
    public IReadOnlyList<PermissionAction> Actions { get; }
    public IReadOnlyList<PermissionImplicationResponse> Implications { get; }

    public PermissionModuleResponse(PermissionModule module, IReadOnlyList<PermissionAction> actions,
        IReadOnlyList<PermissionImplicationResponse> implications)
    {
        Module = module;
        Actions = actions;
        Implications = implications;
    }
}
