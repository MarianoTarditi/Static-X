using Entity;

namespace BLL;

/// <summary>Business rules of the permission catalog: which actions apply to each module, what each action implies and the default trainer group.</summary>
public static class PermissionCatalog
{
    /// <summary>The name given to the automatic group of each gym.</summary>
    public const string DefaultGroupName = "Entrenadores";

    private static readonly IReadOnlyDictionary<PermissionModule, PermissionAction[]> Applicable = new Dictionary<PermissionModule, PermissionAction[]>
    {
        [PermissionModule.Students] = [PermissionAction.View, PermissionAction.Full],
        [PermissionModule.Payments] = [PermissionAction.View, PermissionAction.Create, PermissionAction.Full],
        [PermissionModule.Reception] = [PermissionAction.View, PermissionAction.Create, PermissionAction.Update, PermissionAction.Full],
        [PermissionModule.Routines] = [PermissionAction.View, PermissionAction.Create, PermissionAction.Update, PermissionAction.Delete, PermissionAction.Full],
        [PermissionModule.Invitations] = [PermissionAction.View, PermissionAction.Create, PermissionAction.Delete, PermissionAction.Full],
        // The audit is read-only: it can only be consulted.
        [PermissionModule.Audit] = [PermissionAction.View],
    };

    // These features work on a student, so any of their permissions needs the roster and the profile.
    private static readonly PermissionModule[] StudentBasedModules = [PermissionModule.Reception, PermissionModule.Routines, PermissionModule.Invitations];

    /// <summary>Lists every module with the actions that apply to it, in catalog order.</summary>
    public static IReadOnlyList<(PermissionModule Module, IReadOnlyList<PermissionAction> Actions)> Modules =>
        PermissionModule.All.Select(module => (module, (IReadOnlyList<PermissionAction>)Applicable[module])).ToArray();

    /// <summary>Returns whether the action exists for the module.</summary>
    public static bool IsApplicable(PermissionModule? module, PermissionAction? action) =>
        module is not null && action is not null && Applicable.TryGetValue(module, out var actions) && actions.Contains(action);

    /// <summary>The permissions trainers had before groups existed: full access to every module they could use. The audit is never granted by default.</summary>
    public static IReadOnlyList<(PermissionModule Module, PermissionAction Action)> DefaultTrainerGrants =>
        PermissionModule.All.Where(module => module != PermissionModule.Audit).Select(module => (module, PermissionAction.Full)).ToArray();

    /// <summary>Lists what a granted pair brings along: writing needs reading the same module, and student-based features need reading students. Computed, never persisted.</summary>
    public static IReadOnlyList<(PermissionModule Module, PermissionAction Action)> ImpliedBy(PermissionModule module, PermissionAction action)
    {
        var implied = new List<(PermissionModule, PermissionAction)>();
        if (action != PermissionAction.View && IsApplicable(module, PermissionAction.View)) implied.Add((module, PermissionAction.View));
        if (StudentBasedModules.Contains(module)) implied.Add((PermissionModule.Students, PermissionAction.View));
        return implied;
    }

    /// <summary>Expands granted pairs into every concrete action they allow: Full becomes all actions of its module and implied permissions are added.</summary>
    public static IReadOnlyList<(PermissionModule Module, PermissionAction Action)> Expand(IEnumerable<(PermissionModule Module, PermissionAction Action)> grants)
    {
        var result = new HashSet<(PermissionModule, PermissionAction)>();
        foreach (var (module, action) in grants)
        {
            if (!IsApplicable(module, action)) continue;
            if (action == PermissionAction.Full)
                foreach (var each in Applicable[module]) result.Add((module, each));
            else result.Add((module, action));
            result.UnionWith(ImpliedBy(module, action));
        }
        return result.OrderBy(p => p.Item1.Value).ThenBy(p => p.Item2.Value).ToArray();
    }

    /// <summary>Expands the full catalog, used for gym administrators who always hold every permission.</summary>
    public static IReadOnlyList<(PermissionModule Module, PermissionAction Action)> Everything =>
        Expand(Applicable.SelectMany(pair => pair.Value.Select(action => (pair.Key, action))));
}
