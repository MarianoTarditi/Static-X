using Entity;

namespace BLL.DTOs.AccessControl;

/// <summary>A person's membership in one gym as shown to platform administrators.</summary>
public sealed class PlatformUserMembershipResponse
{
    public int GymId { get; }
    public string GymName { get; }
    public AccountRole Role { get; }
    public bool IsEnabled { get; }
    public bool IsBlocked { get; }

    public PlatformUserMembershipResponse(int gymId, string gymName, AccountRole role, bool isEnabled, bool isBlocked)
    {
        GymId = gymId;
        GymName = gymName;
        Role = role;
        IsEnabled = isEnabled;
        IsBlocked = isBlocked;
    }
}
