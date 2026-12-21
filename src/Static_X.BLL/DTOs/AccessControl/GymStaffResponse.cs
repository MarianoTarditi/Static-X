using Entity;

namespace BLL.DTOs.AccessControl;

/// <summary>A gym administrator or trainer with access state, assignments and effective permissions, without credentials.</summary>
public sealed class GymStaffResponse
{
    public string AccountId { get; }
    public string Email { get; }
    public string FirstName { get; }
    public string LastName { get; }
    public AccountRole Role { get; }
    public bool IsEnabled { get; }
    public bool IsAccepted { get; }
    public bool IsBlocked { get; }
    public bool IsSelf { get; }
    public bool UsesDefaultGroup { get; }
    public IReadOnlyList<int> GroupIds { get; }
    public IReadOnlyList<PermissionDto> DirectPermissions { get; }

    public GymStaffResponse(string accountId, string email, string firstName, string lastName, AccountRole role, bool isEnabled,
        bool isAccepted, bool isBlocked, bool isSelf, bool usesDefaultGroup, IReadOnlyList<int> groupIds, IReadOnlyList<PermissionDto> directPermissions)
    {
        AccountId = accountId;
        Email = email;
        FirstName = firstName;
        LastName = lastName;
        Role = role;
        IsEnabled = isEnabled;
        IsAccepted = isAccepted;
        IsBlocked = isBlocked;
        IsSelf = isSelf;
        UsesDefaultGroup = usesDefaultGroup;
        GroupIds = groupIds;
        DirectPermissions = directPermissions;
    }
}
