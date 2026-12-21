namespace Entity;

/// <summary>Safe projection of an accepted membership whose gym is not live and therefore not selectable.</summary>
public sealed class UnavailableMembershipOption
{
    public int GymId { get; }
    public string GymName { get; }
    public AccountRole Role { get; }
    public GymAvailabilityStatus Status { get; }

    public UnavailableMembershipOption(int gymId, string gymName, AccountRole role, GymAvailabilityStatus status)
    {
        GymId = gymId;
        GymName = gymName;
        Role = role;
        Status = status;
    }
}
