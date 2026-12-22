namespace Entity;

/// <summary>Safe fields of a gym administrator or trainer membership with its permission assignments, without credentials.</summary>
public sealed class GymStaffProjection
{
    public string AccountId { get; }
    public string Email { get; }
    public string FirstName { get; }
    public string LastName { get; }
    public AccountRole Role { get; }
    public bool IsEnabled { get; }
    public bool IsAccepted { get; }
    public bool IsBlocked { get; }
    public IReadOnlyList<int> GroupIds { get; }
    public IReadOnlyList<MembershipPermission> DirectPermissions { get; }

    public GymStaffProjection(string accountId, string email, string firstName, string lastName, AccountRole role, bool isEnabled,
        bool isAccepted, bool isBlocked, IReadOnlyList<int> groupIds, IReadOnlyList<MembershipPermission> directPermissions)
    {
        AccountId = accountId;
        Email = email;
        FirstName = firstName;
        LastName = lastName;
        Role = role;
        IsEnabled = isEnabled;
        IsAccepted = isAccepted;
        IsBlocked = isBlocked;
        GroupIds = groupIds;
        DirectPermissions = directPermissions;
    }
}
