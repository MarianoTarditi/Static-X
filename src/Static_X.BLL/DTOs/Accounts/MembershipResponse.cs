using Entity;

namespace BLL.DTOs.Accounts;

public sealed class MembershipResponse
{
    public int GymId { get; }
    public string GymName { get; }
    public AccountRole Role { get; }

    public MembershipResponse(int gymId, string gymName, AccountRole role)
    {
        GymId = gymId;
        GymName = gymName;
        Role = role;
    }
}
