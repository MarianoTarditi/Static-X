using Entity;

namespace DAL.Repositories.Models;

/// <summary>The persisted permission facts of one staff membership: its explicit grants and, when stored, the gym default group grants.</summary>
public sealed class StaffGrantSnapshot
{
    public bool MembershipFound { get; }
    public bool HasAssignments { get; }
    public IReadOnlyList<MembershipPermission> Grants { get; }
    public IReadOnlyList<MembershipPermission>? DefaultGroupGrants { get; }

    public StaffGrantSnapshot(bool membershipFound, bool hasAssignments, IReadOnlyList<MembershipPermission> grants,
        IReadOnlyList<MembershipPermission>? defaultGroupGrants)
    {
        MembershipFound = membershipFound;
        HasAssignments = hasAssignments;
        Grants = grants;
        DefaultGroupGrants = defaultGroupGrants;
    }
}
