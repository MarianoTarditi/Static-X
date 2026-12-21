using Entity;

namespace BLL.DTOs.Accounts;

/// <summary>Read-only membership in a gym that is not live; never selectable.</summary>
public sealed class UnavailableMembershipResponse
{
    public int GymId { get; }
    public string GymName { get; }
    public AccountRole Role { get; }
    /// <summary>Machine-readable reason: <c>PendingActivation</c> or <c>Suspended</c>.</summary>
    public string Status { get; }

    public UnavailableMembershipResponse(int gymId, string gymName, AccountRole role, string status)
    {
        GymId = gymId;
        GymName = gymName;
        Role = role;
        Status = status;
    }
}
